using FF14DiceBridge;

// 真机联调：以插件同样身份连到本机海豹，验证「不同角色名 → 不同 QQ 号 → 回包用各自名字」。
var url = args.Length > 0 ? args[0] : "ws://127.0.0.1:54131/ws";
var replies = new List<(long Gid, string Text)>();
var logs = new List<string>();
var failures = new List<string>();

var config = new Configuration { ServerUrl = url, SelfId = 10000, DebugLog = true };
var bridge = new OneBotBridge(
    config,
    message => { logs.Add(message); Console.WriteLine("[log] " + message); },
    (gid, text) => { replies.Add((gid, text)); Console.WriteLine($"[game] group={gid} text={text}"); });

void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + name + (ok || detail.Length == 0 ? "" : "  -> " + detail));
    if (!ok) failures.Add(name);
}

var deadline = DateTime.UtcNow.AddSeconds(10);
while (!bridge.IsConnected && DateTime.UtcNow < deadline)
{
    await Task.Delay(200);
}

Check("连上海豹", bridge.IsConnected, url);
if (!bridge.IsConnected)
{
    Console.WriteLine($"日志: {string.Join(" | ", logs)}");
    return 1;
}

await Task.Delay(400);

var party = ChatChannels.FromGroupId(9102);

// 两个不同角色名各掷一次
bridge.PublishMessage(party, "沈泽安", ".r 1d100");
Console.WriteLine("[test] 沈泽安 掷了 .r 1d100");
await Task.Delay(3000);
bridge.PublishMessage(party, "测试队友", ".r 1d100");
Console.WriteLine("[test] 测试队友 掷了 .r 1d100");

deadline = DateTime.UtcNow.AddSeconds(15);
while (replies.Count < 2 && DateTime.UtcNow < deadline)
{
    await Task.Delay(200);
}

Console.WriteLine();
foreach (var r in replies)
{
    Console.WriteLine("   回复: " + r.Text);
}

Check("收到 2 条回包", replies.Count >= 2, replies.Count.ToString());
Check("回包里出现了「沈泽安」的名字", replies.Any(r => r.Text.Contains("沈泽安")));
Check("回包里出现了「测试队友」的名字", replies.Any(r => r.Text.Contains("测试队友")));

bridge.Dispose();
Console.WriteLine();
Console.WriteLine(failures.Count == 0 ? "全部通过" : "失败项: " + string.Join(", ", failures));
return failures.Count == 0 ? 0 : 1;
