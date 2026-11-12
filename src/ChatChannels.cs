using Dalamud.Game.Text;

namespace FF14DiceBridge;

/// <summary>把 FF14 的聊天频道映射成 OneBot 里的“群”，这样海豹回复时能原路返回。</summary>
public sealed class DiceChannel
{
    public DiceChannel(XivChatType type, long groupId, string sendPrefix, string label)
    {
        Type = type;
        GroupId = groupId;
        SendPrefix = sendPrefix;
        Label = label;
    }

    public XivChatType Type { get; }
    public long GroupId { get; }
    public string SendPrefix { get; }
    public string Label { get; }
}

public static class ChatChannels
{
    public static readonly DiceChannel[] All =
    {
        new(XivChatType.Say, 9101, "/s ", "说话"),
        new(XivChatType.Party, 9102, "/p ", "小队"),
        new(XivChatType.Yell, 9103, "/y ", "呼喊"),
        new(XivChatType.Shout, 9104, "/sh ", "喊话"),
        new(XivChatType.FreeCompany, 9105, "/fc ", "部队"),
        new(XivChatType.Alliance, 9106, "/a ", "团队"),
        new(XivChatType.CrossParty, 9107, "/p ", "跨服小队"),
    };

    public static DiceChannel FromChatType(XivChatType type)
    {
        foreach (var channel in All)
        {
            if (channel.Type == type)
            {
                return channel;
            }
        }

        return null;
    }

    public static DiceChannel FromGroupId(long groupId)
    {
        foreach (var channel in All)
        {
            if (channel.GroupId == groupId)
            {
                return channel;
            }
        }

        return null;
    }
}
