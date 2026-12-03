# FF14 骰子桥（FF14DiceBridge）

把 [海豹核心](https://github.com/sealdice/sealdice-core) 的骰子搬进最终幻想14的聊天框：队伍里敲 `/p .r 1d100`，海豹算完，结果直接出现在同一个频道。

![build](https://github.com/ERRT-LIE/FF14DiceBridge/actions/workflows/build.yml/badge.svg)
![license](https://img.shields.io/badge/license-MIT-blue)
![dalamud](https://img.shields.io/badge/Dalamud-API%2015-6f42c1)

> 面向**国服 FF14 + 卫月（XIVLauncherCN / Dalamud 15.x）**。插件通过 Dalamud 公开 API 收发聊天，不读写游戏文件、不模拟按键。

## 工作原理

```
游戏内聊天  ──►  Dalamud 插件（本插件）  ──►  OneBot v11（WebSocket）  ──►  海豹核心
   ▲                 连 ws://127.0.0.1:54131/ws                       │
   └──────────────────  send_group_msg  ◄─────────────────────────────┘
```

| 一方 | OneBot 角色 | 说明 |
| --- | --- | --- |
| 海豹核心 | 服务端 | 在 `127.0.0.1:54131` 监听 `/ws`（界面里叫「反向 WebSocket」） |
| 本插件 | 实现端（客户端） | 主动连海豹，上报聊天、显示回复，断线 3 秒自动重连 |

**每个角色名映射一个稳定的伪 QQ 号**（`100000000 + FNV1a(name) % 900000000`），所以「谁掷的算谁的」，海豹回包里也用该角色自己的名字。

## 安装

### 方式一：走 Dalamud 三方仓库（推荐）

游戏内 `/xlplugins` → 设置 → 自定义插件仓库 → 添加：

```
https://raw.githubusercontent.com/ERRT-LIE/FF14DiceBridge/main/repo.json
```

然后在「所有插件」里搜「骰子桥」→ 安装。更新时点一下即可。

### 方式二：手动装

下载 [Releases](https://github.com/ERRT-LIE/FF14DiceBridge/releases/latest) 里的 `FF14DiceBridge.zip`，解压到：

```
%APPDATA%\XIVLauncherCN\installedPlugins\FF14DiceBridge\1.1.0.0\
├── FF14DiceBridge.dll
├── FF14DiceBridge.json
└── FF14DiceBridge.pdb
```

### 方式三：clone 自己编

```powershell
git clone https://github.com/ERRT-LIE/FF14DiceBridge.git
cd FF14DiceBridge
.\install.ps1      # 编译 + 复制到 installedPlugins / devPlugins
```

## 海豹侧配置

海豹 WebUI → 账号管理 → 添加账号：

| 字段 | 值 |
| --- | --- |
| 协议 | OneBot v11（pureonebot） |
| 连接方式 | 反向 WebSocket（海豹做服务端） |
| `reverseAddr` | `127.0.0.1:54131`（**主机:端口，不要写 `ws://`**） |
| `reverseSuffix` | `/ws` |
| `account` | `10000` |

嫌点得烦可以用仓库里的脚本一键建号：

```powershell
.\setup-seadice-account.ps1          # WebUI 有密码就加 -Password "xxx"
```

## 使用

重启游戏后，在小队/说话/呼喊/喊话/部队/团队频道发：

```
/p .r 1d100
/p .ra 侦查
/s 。draw 疯狂山脉
```

回复打回同一频道。以 `/` 开头的游戏内斜杠命令不转发；纯图片（`[CQ:image]`）会被丢弃。

### 频道映射

| FF14 频道 | OneBot `group_id` | 回复用 |
| --- | --- | --- |
| 说话 Say | 9101 | `/s` |
| 小队 Party | 9102 | `/p` |
| 呼喊 Yell | 9103 | `/y` |
| 喊话 Shout | 9104 | `/sh` |
| 部队 FC | 9105 | `/fc` |
| 团队 Alliance | 9106 | `/a` |
| 跨服小队 CrossParty | 9107 | `/p` |

### 游戏内指令

| 指令 | 作用 |
| --- | --- |
| `/dicebridge` | 看状态 |
| `/dicebridge toggle` | 一键切换总开关（绑宏用） |
| `/dicebridge on` / `off` | 固定开 / 关转发 |
| `/dicebridge say` | 切换「说话」频道转发；也可 `say on` / `say off` |
| `/dicebridge url ws://127.0.0.1:54131/ws` | 改海豹端点 |
| `/dicebridge prefix .。` | 改触发前缀 |
| `/dicebridge debug` | 打印 OneBot 原始帧 |
| `/dicebridge test` | 往小队频道发自检消息 |

命令**可以在游戏宏里执行**，做一个热键栏宏即可一键开关：

```
/dicebridge toggle
```

## 排错

先跑自检脚本，它会把游戏进程、插件文件、`dalamud.log`、54131 监听/连接、海豹账号配置一次性查完：

```powershell
.\diagnose.ps1
```

完整的手册见 [docs/操作手册.md](docs/操作手册.md)（仓库里也有 docx / pdf 版本）。

## 构建

```powershell
dotnet build src\FF14DiceBridge.csproj -c Release
```

编译期需要以下程序集（默认取 `%APPDATA%\XIVLauncherCN\addon\Hooks\dev\`，可用 `-p:DalamudDevPath=<目录>` 覆盖）：

`Dalamud.dll`、`FFXIVClientStructs.dll`、`Lumina.dll`、`InteropGenerator.Runtime.dll`

CI（`.github/workflows/build.yml`）会自动下载 Dalamud 开发程序集再构建；打 tag（`v1.1.0`）会触发 `release.yml`，构建并把 `FF14DiceBridge.zip` 作为 Release 附件发布。

真机联调（会用本机正在跑的海豹掷两次，验证不同角色名对应不同身份）：

```powershell
dotnet run --project tools\ProbeClient\ProbeClient.csproj -c Release
```

## 目录结构

```
src/                      插件源码
  OneBotLink.cs           WebSocket 客户端（握手 / mask 帧 / 重连）
  OneBotBridge.cs         OneBot v11 业务（事件上行、send_group_msg 下行、CQ 码、身份映射）
  ChatChannels.cs         频道 ↔ 伪 group_id ↔ 回复前缀
  Plugin.cs               Dalamud 接线（聊天事件、聊天框发送、指令）
  Configuration.cs        配置
docs/                     操作手册（md / docx / pdf）
tools/ProbeClient/        真机联调探针
repo.json                 Dalamud 三方仓库清单
install.ps1               编译 + 部署
setup-seadice-account.ps1 一键建海豹账号
diagnose.ps1              自检
pack.ps1 / make-release.ps1  打包
```

## 注意

- 只支持**国服卫月 + Dalamud API 15**；大连版本更新后需要重新编译。
- 本插件不含海豹核心本体，需要你自己跑一个海豹。
- 角色改名等于换了个伪 QQ 号，人物卡/信任状态不会跟随。
- 暂不支持 `tell`（私聊）频道；单条回复超过 400 字符会被截断。

## License

[MIT](LICENSE)
