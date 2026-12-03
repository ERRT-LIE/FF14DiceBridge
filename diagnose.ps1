<#
.SYNOPSIS
    FF14 骰子桥自检：把“装没装、连没连、跑没跑”一次性查清楚。

.EXAMPLE
    .\diagnose.ps1
#>
param(
    [string]$Account = '10000',
    [int]$Port = 54131,
    [string]$SealApi = 'http://127.0.0.1:3211/sd-api'
)

$ErrorActionPreference = 'Continue'
$problems = New-Object System.Collections.Generic.List[string]

function Section([string]$title) {
    Write-Host ''
    Write-Host "== $title ==" -ForegroundColor Cyan
}

function Ok([string]$text) { Write-Host "  [OK]   $text" -ForegroundColor Green }
function Bad([string]$text) { Write-Host "  [!!]   $text" -ForegroundColor Red; $problems.Add($text) }
function Info([string]$text) { Write-Host "  [..]   $text" }

# 自动找当前装的版本号目录，避免每次发版都要改脚本
$instRoot = Join-Path $env:APPDATA 'XIVLauncherCN\installedPlugins\FF14DiceBridge'
$dllPath = $null
if (Test-Path $instRoot) {
    $dllPath = Get-ChildItem $instRoot -Recurse -Filter 'FF14DiceBridge.dll' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $dllPath) { $dllPath = Join-Path $instRoot '1.1.0.0\FF14DiceBridge.dll' }
$devPath = Join-Path $env:APPDATA 'XIVLauncherCN\devPlugins\FF14DiceBridge\FF14DiceBridge.dll'
$logPath = Join-Path $env:APPDATA 'XIVLauncherCN\dalamud.log'

Section '游戏与插件'
$game = Get-Process ffxiv_dx11 -ErrorAction SilentlyContinue
if ($game) {
    Ok ("游戏在运行（PID {0}，启动于 {1:HH:mm:ss}）" -f $game.Id, $game.StartTime)
}
else {
    Bad '游戏没在运行'
}

foreach ($p in @($dllPath, $devPath)) {
    if (Test-Path $p) {
        $i = Get-Item $p
        Ok ("插件文件存在：{0}（{1} 字节，{2:yyyy-MM-dd HH:mm}）" -f (Split-Path $p -Parent), $i.Length, $i.LastWriteTime)
    }
    else {
        Bad "缺少插件文件：$p"
    }
}

if ((Test-Path $dllPath) -and (Test-Path $devPath)) {
    $h1 = (Get-FileHash $dllPath).Hash
    $h2 = (Get-FileHash $devPath).Hash
    if ($h1 -eq $h2) { Ok '两份 DLL 内容一致' } else { Info '两份 DLL 不一致（installedPlugins 与 devPlugins 版本不同，通常不影响）' }
}

Section 'Dalamud 日志'
if (Test-Path $logPath) {
    $hits = Get-Content $logPath -Tail 3000 -ErrorAction SilentlyContinue | Select-String -Pattern 'FF14DiceBridge'
    if ($hits) {
        $hits | Select-Object -Last 6 | ForEach-Object { Info $_.Line.Trim() }
        if ($hits | Where-Object { $_.Line -match 'fail|error|exception' -and $_.Line -notmatch 'Loading|Loaded' }) {
            Info '日志里有可疑的 fail/error，逐行看上面几行'
        }
    }
    else {
        Info '最近 3000 行里没有插件的日志（正常：插件只在加载/报错时写日志）'
    }
}
else {
    Bad "找不到 Dalamud 日志：$logPath"
}

Section "海豹 OneBot 端点（$Port）"
$listen = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue
if ($listen) {
    Ok ("端口 {0} 正在监听（PID {1}）" -f $Port, $listen[0].OwningProcess)
}
else {
    Bad "端口 $Port 没有监听：海豹那边的账号没建好，或者 reverseAddr 写成了 ws:// 开头"
}

$est = Get-NetTCPConnection -LocalPort $Port -State Established -ErrorAction SilentlyContinue
if ($est) {
    Ok '有连接已建立（插件连上了海豹）'
}
else {
    Bad '没有已建立的连接：插件没加载，或插件连不上'
}

Section '海豹账号配置'
try {
    $signin = Invoke-RestMethod -Uri "$SealApi/signin" -Method Post -Body '{"password":""}' -ContentType 'application/json' -TimeoutSec 10
    $headers = @{ token = $signin.token }
    $list = Invoke-RestMethod -Uri "$SealApi/im_connections/list" -Headers $headers -TimeoutSec 10
    $ep = $list | Where-Object { $_.userId -eq "QQ:$Account" }
    if ($ep) {
        Ok ("找到账号 QQ:{0}  protocol={1}  enable={2}" -f $Account, $ep.protocolType, $ep.enable)
        Info ("adapter: " + ($ep.adapter | ConvertTo-Json -Compress))
        if ($ep.adapter.reverseUrl -match '^ws://') {
            Bad 'reverseUrl 写成了 ws:// URL，海豹会监听失败；应该是 主机:端口'
        }
        if ($ep.adapter.reverseSuffix -and $ep.adapter.reverseSuffix -ne '/ws') {
            Info ("reverseSuffix = " + $ep.adapter.reverseSuffix + "（插件默认连 /ws，不一致就改插件地址）")
        }
    }
    else {
        Bad "海豹里没有 QQ:$Account 这个账号，跑 setup-seadice-account.ps1"
    }
}
catch {
    Bad "调海豹 WebUI 接口失败：$($_.Exception.Message)（WebUI 没开 / 设了密码 / 端口不是 3211）"
}

Section '结论'
if ($problems.Count -eq 0) {
    Write-Host '  一切正常。游戏里 /dicebridge 看插件状态，频道里发 /p .r 1d100 试一掷。' -ForegroundColor Green
}
else {
    Write-Host "  有 $($problems.Count) 个问题：" -ForegroundColor Yellow
    $problems | ForEach-Object { Write-Host "   - $_" }
}
