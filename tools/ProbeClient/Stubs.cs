// 仅用于离线自测：替代 Dalamud 的最小桩件。
namespace Dalamud.Configuration
{
    public interface IPluginConfiguration
    {
        int Version { get; set; }
    }
}

namespace Dalamud.Game.Text
{
    public enum XivChatType
    {
        Say = 21,
        Party = 22,
        Yell = 23,
        Shout = 24,
        FreeCompany = 25,
        Alliance = 26,
        CrossParty = 27,
    }
}
