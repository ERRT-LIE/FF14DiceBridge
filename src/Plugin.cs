using System.Collections.Concurrent;
using Dalamud.Game.Chat;
using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace FF14DiceBridge;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/dicebridge";
    private const string LogTag = "FF14骰子桥";

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IChatGui _chat;
    private readonly ICommandManager _commands;
    private readonly IClientState _clientState;
    private readonly IFramework _framework;
    private readonly IPluginLog _log;

    private readonly ConcurrentQueue<(string Text, DateTime At)> _recentSend = new();
    private Configuration _config;
    private OneBotBridge _bridge;
    private bool _disposed;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        IChatGui chat,
        ICommandManager commands,
        IClientState clientState,
        IFramework framework,
        IPluginLog log)
    {
        _pluginInterface = pluginInterface;
        _chat = chat;
        _commands = commands;
        _clientState = clientState;
        _framework = framework;
        _log = log;

        _config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        _chat.ChatMessage += OnChatMessage;
        _commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "骰子桥：/dicebridge 看状态，on|off 开关，url ws://127.0.0.1:54131/ws 改地址，prefix .。 改触发符",
            ShowInHelp = true,
        });

        StartBridge();

        Print($"已加载，{_bridge.StatusText}");
        Print("海豹里建一个 OneBot v11 账号：连接方式选「反向 WS（海豹做服务端）」，地址 127.0.0.1:54131，QQ 号 10000。");
    }

    private void StartBridge()
    {
        _bridge = new OneBotBridge(_config, Print, SendToGame);
    }

    private void OnChatMessage(IHandleableChatMessage message)
    {
        if (_disposed || !_config.Enabled || _bridge == null)
        {
            return;
        }

        var kind = message.LogKind;
        var channel = ChatChannels.FromChatType(kind);
        if (channel == null)
        {
            return;
        }

        var text = message.Message?.TextValue?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        // 游戏内 / 开头的斜杠命令不转发
        if (text.StartsWith('/') || text.StartsWith('／'))
        {
            return;
        }

        if (!HasTriggerPrefix(text))
        {
            return;
        }

        if (WasJustSent(text))
        {
            return;
        }

        var sender = message.Sender?.TextValue?.Trim();
        if (string.IsNullOrEmpty(sender))
        {
            sender = "光之战士";
        }

        _bridge.PublishMessage(channel, sender, text);
    }

    private bool HasTriggerPrefix(string text)
    {
        var prefixes = _config.Prefixes;
        if (string.IsNullOrEmpty(prefixes))
        {
            return false;
        }

        foreach (var ch in prefixes)
        {
            if (text[0] == ch)
            {
                return true;
            }
        }

        return false;
    }

    private bool WasJustSent(string text)
    {
        var now = DateTime.UtcNow;
        while (_recentSend.TryPeek(out var item))
        {
            if ((now - item.At).TotalSeconds > 10)
            {
                _recentSend.TryDequeue(out _);
                continue;
            }

            break;
        }

        foreach (var item in _recentSend)
        {
            if (string.Equals(item.Text, text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void SendToGame(long groupId, string text)
    {
        if (!_clientState.IsLoggedIn)
        {
            Print("还没登录游戏，这条回复被丢弃：" + text);
            return;
        }

        var channel = ChatChannels.FromGroupId(groupId) ?? ChatChannels.FromGroupId(ChatChannels.All[1].GroupId);
        var line = channel.SendPrefix + text;
        if (line.Length > _config.MaxLineLength)
        {
            line = line[.._config.MaxLineLength];
        }

        _recentSend.Enqueue((text, DateTime.UtcNow));
        _framework.RunOnFrameworkThread(() => SendChatLine(line));
    }

    private unsafe void SendChatLine(string line)
    {
        try
        {
            var uiModule = UIModule.Instance();
            if (uiModule == null)
            {
                Print("UIModule 还没准备好，发送失败。");
                return;
            }

            var utf8 = new Utf8String(line);
            try
            {
                uiModule->ProcessChatBoxEntry(&utf8, IntPtr.Zero, false);
            }
            finally
            {
                Utf8String.StaticDispose(ref utf8);
            }
        }
        catch (Exception ex)
        {
            _log.Error(ex, "发送游戏聊天失败");
        }
    }

    private void OnCommand(string command, string args)
    {
        var input = (args ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            PrintStatus();
            return;
        }

        var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (parts[0].ToLowerInvariant())
        {
            case "on":
                _config.Enabled = true;
                SaveConfig();
                Print("转发已开启。");
                break;

            case "off":
                _config.Enabled = false;
                SaveConfig();
                Print("转发已关闭（游戏内聊天不再发给海豹）。");
                break;

            case "url":
                if (parts.Length > 1 && parts[1].StartsWith("ws", StringComparison.OrdinalIgnoreCase))
                {
                    _config.ServerUrl = parts[1];
                    SaveConfig();
                    _bridge.Restart();
                    Print("海豹端点已改为 " + parts[1]);
                }
                else
                {
                    Print("用法：/dicebridge url ws://127.0.0.1:54131/ws");
                }

                break;

            case "prefix":
                if (parts.Length > 1)
                {
                    _config.Prefixes = parts[1];
                    SaveConfig();
                    Print("触发前缀已改为：" + _config.Prefixes);
                }
                else
                {
                    Print("用法：/dicebridge prefix .。");
                }

                break;

            case "debug":
                _config.DebugLog = !_config.DebugLog;
                SaveConfig();
                Print("调试日志：" + (_config.DebugLog ? "开" : "关"));
                break;

            case "test":
                SendToGame(ChatChannels.All[1].GroupId, "骰子桥自检 OK");
                Print("已往小队频道发一条自检消息。");
                break;

            default:
                PrintStatus();
                break;
        }
    }

    private void PrintStatus()
    {
        Print("—— FF14 骰子桥 ——");
        Print(_config.Enabled ? "状态：开启" : "状态：已关闭");
        Print(_bridge != null ? _bridge.StatusText : "未启动");
        Print("海豹端点：" + _config.ServerUrl);
        Print("触发前缀：" + _config.Prefixes);
        Print("频道对应：说话 9101 / 小队 9102 / 呼喊 9103 / 喊话 9104 / 部队 9105 / 团队 9106");
    }

    private void SaveConfig()
    {
        _pluginInterface.SavePluginConfig(_config);
    }

    private void Print(string message)
    {
        try
        {
            _chat.Print(message, LogTag);
        }
        catch
        {
            // 插件卸载过程中可能失败，忽略
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _chat.ChatMessage -= OnChatMessage;

        try
        {
            _commands.RemoveHandler(CommandName);
        }
        catch
        {
            // ignore
        }

        _bridge?.Dispose();
        _bridge = null;

        try
        {
            SaveConfig();
        }
        catch
        {
            // ignore
        }
    }
}
