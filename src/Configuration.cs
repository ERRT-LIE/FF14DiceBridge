using Dalamud.Configuration;

namespace FF14DiceBridge;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>是否把游戏内聊天转发给海豹核心。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>是否转发「说话」频道（Say）。单独开关，方便用宏只控制说话频道。</summary>
    public bool SayEnabled { get; set; } = true;

    /// <summary>海豹核心的 OneBot 反向 WS 端点（海豹作为服务端监听，本插件主动连过去）。</summary>
    public string ServerUrl { get; set; } = "ws://127.0.0.1:54131/ws";

    /// <summary>伪造的 QQ 号（OneBot 的 self_id），海豹账号里填 10000。</summary>
    public long SelfId { get; set; } = 10000;

    /// <summary>触发前缀，命中任意一个字符才会转发给海豹。</summary>
    public string Prefixes { get; set; } = ".。";

    /// <summary>把收到的 OneBot 原始帧打进日志，排查用。</summary>
    public bool DebugLog { get; set; }

    /// <summary>单条游戏内聊天的最大长度，超出会被截断。</summary>
    public int MaxLineLength { get; set; } = 400;

    /// <summary>是否在连上海豹时也把游戏内系统提示打印到聊天框。</summary>
    public bool AnnounceConnection { get; set; } = true;
}
