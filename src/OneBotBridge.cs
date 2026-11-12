using System.Collections.Concurrent;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace FF14DiceBridge;

/// <summary>
/// OneBot v11 实现端的业务层：把游戏聊天包装成群消息事件发给海豹，
/// 再把海豹发回来的 send_group_msg 等动作翻译成游戏内聊天。
/// </summary>
public sealed class OneBotBridge : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex CqCodeRegex = new(@"\[CQ:[^\]]*\]", RegexOptions.Compiled);

    private readonly OneBotLink _link = new();
    private readonly ConcurrentDictionary<string, long> _nameToId = new();
    private readonly ConcurrentDictionary<long, string> _idToName = new();
    private readonly Configuration _config;
    private readonly Action<string> _log;
    private readonly Action<long, string> _sendToGame;
    private long _messageId;

    public OneBotBridge(Configuration config, Action<string> log, Action<long, string> sendToGame)
    {
        _config = config;
        _log = log;
        _sendToGame = sendToGame;

        _link.OnLog += SafeLog;
        _link.OnConnected += OnConnected;
        _link.OnText += OnFrame;
        _link.Start(config.ServerUrl, config.SelfId);
    }

    public bool IsConnected => _link.Connected;

    public string Url => _config.ServerUrl;

    public string StatusText => IsConnected
        ? $"已连上海豹（{_config.ServerUrl}）"
        : $"等待海豹（{_config.ServerUrl}）";

    public void Restart()
    {
        _link.Start(_config.ServerUrl, _config.SelfId);
    }

    public void PublishMessage(DiceChannel channel, string sender, string text)
    {
        if (!IsConnected)
        {
            SafeLog("海豹未连接，这条消息被丢弃。");
            return;
        }

        var userId = PlayerIdFor(sender);
        var eventNode = new JsonObject
        {
            ["post_type"] = "message",
            ["message_type"] = "group",
            ["sub_type"] = "normal",
            ["time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["self_id"] = _config.SelfId,
            ["group_id"] = channel.GroupId,
            ["user_id"] = userId,
            ["message_id"] = Interlocked.Increment(ref _messageId),
            ["font"] = 0,
            ["sender"] = new JsonObject
            {
                ["user_id"] = userId,
                ["nickname"] = sender,
                ["card"] = sender,
                ["role"] = "member",
            },
            ["message"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["data"] = new JsonObject { ["text"] = text },
            }),
            ["raw_message"] = text,
            ["original_message"] = text,
        };

        _link.SendText(eventNode.ToJsonString(JsonOpts));
        if (_config.DebugLog)
        {
            SafeLog($"-> {channel.Label} {sender}: {text}");
        }
    }

    /// <summary>
    /// 每个 FF14 角色名映射到一个稳定的伪 QQ 号，这样海豹认人时就是「谁掷的算谁的」，
    /// 回包里也会用这个角色自己的名字。
    /// </summary>
    private long PlayerIdFor(string name)
    {
        return _nameToId.GetOrAdd(name, key =>
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (var ch in key)
                {
                    hash ^= ch;
                    hash *= 16777619u;
                }

                var id = 100_000_000L + (hash % 900_000_000L);
                _idToName[id] = key;
                return id;
            }
        });
    }

    private void OnConnected()
    {
        var lifecycle = new JsonObject
        {
            ["post_type"] = "meta_event",
            ["meta_event_type"] = "lifecycle",
            ["sub_type"] = "connect",
            ["time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["self_id"] = _config.SelfId,
            ["interval"] = 5000,
        };
        _link.SendText(lifecycle.ToJsonString(JsonOpts));
    }

    private void OnFrame(string json)
    {
        if (_config.DebugLog)
        {
            SafeLog("<- " + Shorten(json, 500));
        }

        JsonObject request;
        try
        {
            request = JsonNode.Parse(json) as JsonObject;
        }
        catch (Exception ex)
        {
            SafeLog("解析 OneBot 帧失败: " + ex.Message);
            return;
        }

        if (request == null)
        {
            return;
        }

        var action = TryGetString(request["action"]);
        if (string.IsNullOrEmpty(action))
        {
            return;
        }

        var parameters = request["params"] as JsonObject ?? new JsonObject();
        var echo = request["echo"]?.DeepClone();
        JsonNode data = null;
        var ok = true;

        switch (action)
        {
            case "get_login_info":
                data = new JsonObject
                {
                    ["user_id"] = _config.SelfId,
                    ["nickname"] = "FF14骰子桥",
                };
                break;

            case "get_version_info":
                data = new JsonObject
                {
                    ["app_name"] = "ff14-dice-bridge",
                    ["app_version"] = "1.0.0",
                    ["protocol_version"] = "v11",
                };
                break;

            case "get_status":
                data = new JsonObject { ["online"] = true, ["good"] = true };
                break;

            case "can_send_image":
            case "can_send_record":
                data = new JsonObject { ["yes"] = false };
                break;

            case "get_group_list":
                data = BuildGroupList();
                break;

            case "get_group_info":
                data = BuildGroupInfo(ReadLong(parameters, "group_id"));
                break;

            case "get_group_member_info":
                data = BuildMemberInfo(parameters);
                break;

            case "get_friend_list":
                data = new JsonArray();
                break;

            case "send_group_msg":
            case "send_msg":
            case "send_private_msg":
            {
                var groupId = ReadLong(parameters, "group_id");
                var text = ExtractText(parameters["message"]);
                if (string.IsNullOrWhiteSpace(text))
                {
                    // 海豹偶尔会发纯图片（比如牌堆里的图），FF14 聊天框没法显示，直接跳过。
                    ok = false;
                    break;
                }

                _sendToGame(groupId, text);
                data = new JsonObject { ["message_id"] = Interlocked.Increment(ref _messageId) };
                break;
            }

            case "send_group_forward_msg":
            case "send_private_forward_msg":
                data = new JsonObject { ["message_id"] = Interlocked.Increment(ref _messageId) };
                break;

            default:
                data = new JsonObject();
                break;
        }

        var response = new JsonObject
        {
            ["status"] = ok ? "ok" : "failed",
            ["retcode"] = ok ? 0 : 100,
            ["data"] = data ?? new JsonObject(),
            ["echo"] = echo,
        };

        _link.SendText(response.ToJsonString(JsonOpts));
    }

    private JsonArray BuildGroupList()
    {
        var array = new JsonArray();
        foreach (var channel in ChatChannels.All)
        {
            array.Add(new JsonObject
            {
                ["group_id"] = channel.GroupId,
                ["group_name"] = "FF14·" + channel.Label,
                ["member_count"] = 1,
                ["max_member_count"] = 100,
            });
        }

        return array;
    }

    private JsonObject BuildGroupInfo(long groupId)
    {
        var channel = ChatChannels.FromGroupId(groupId);
        return new JsonObject
        {
            ["group_id"] = groupId,
            ["group_name"] = channel != null ? "FF14·" + channel.Label : "FF14",
            ["member_count"] = 1,
            ["max_member_count"] = 100,
        };
    }

    private JsonObject BuildMemberInfo(JsonObject parameters)
    {
        var userId = ReadLong(parameters, "user_id");
        var name = _idToName.TryGetValue(userId, out var known) ? known : "光之战士";
        return new JsonObject
        {
            ["group_id"] = ReadLong(parameters, "group_id"),
            ["user_id"] = userId,
            ["nickname"] = name,
            ["card"] = name,
            ["role"] = "member",
        };
    }

    private static string ExtractText(JsonNode node)
    {
        if (node == null)
        {
            return string.Empty;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out var plain))
        {
            return UnescapeCq(CqCodeRegex.Replace(plain, string.Empty)).Trim();
        }

        if (node is JsonArray segments)
        {
            var builder = new StringBuilder();
            foreach (var item in segments)
            {
                if (item is not JsonObject segment)
                {
                    continue;
                }

                if (TryGetString(segment["type"]) != "text")
                {
                    continue;
                }

                var data = segment["data"] as JsonObject;
                builder.Append(UnescapeCq(TryGetString(data?["text"]) ?? string.Empty));
            }

            return builder.ToString().Trim();
        }

        return string.Empty;
    }

    private static string UnescapeCq(string text)
    {
        return text
            .Replace("&#91;", "[", StringComparison.Ordinal)
            .Replace("&#93;", "]", StringComparison.Ordinal)
            .Replace("&#44;", ",", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);
    }

    private static string TryGetString(JsonNode node)
    {
        if (node == null)
        {
            return null;
        }

        try
        {
            return node.GetValue<string>();
        }
        catch
        {
            return node.ToJsonString();
        }
    }

    private static long ReadLong(JsonObject obj, string key)
    {
        var node = obj?[key];
        if (node == null)
        {
            return 0;
        }

        try
        {
            return node.GetValue<long>();
        }
        catch
        {
            return long.TryParse(node.ToString(), out var parsed) ? parsed : 0;
        }
    }

    private static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= max)
        {
            return text;
        }

        return text[..max] + "…";
    }

    private void SafeLog(string message)
    {
        try
        {
            _log(message);
        }
        catch
        {
            // ignore
        }
    }

    public void Dispose()
    {
        _link.Dispose();
    }
}
