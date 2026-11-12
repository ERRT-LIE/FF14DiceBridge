<#
.SYNOPSIS
    备用方案：把 FF14 骰子桥注册成卫月的「开发者插件」（需要游戏已关闭）。

.DESCRIPTION
    仅当 installedPlugins 自动加载没生效时才需要跑这个。会先备份 dalamudConfig.json，
    然后打开 DevMode 并把插件 DLL 路径写进 DevPluginLoadLocations。
    跑完重开游戏，在 /xlplugins -> Dev Tools 里加载一次。
#>
$ErrorActionPreference = 'Stop'

if (Get-Process ffxiv_dx11 -ErrorAction SilentlyContinue) {
    throw '游戏正在运行，Dalamud 退出时会覆写配置。请先完全退出游戏再运行。'
}

$dll = Join-Path $env:APPDATA 'XIVLauncherCN\devPlugins\FF14DiceBridge\FF14DiceBridge.dll'
if (-not (Test-Path $dll)) { throw "找不到 $dll，先跑 install.ps1" }

$cfgPath = Join-Path $env:APPDATA 'XIVLauncherCN\dalamudConfig.json'
if (-not (Test-Path $cfgPath)) { throw "找不到 $cfgPath" }

Copy-Item $cfgPath "$cfgPath.bak" -Force
$text = [System.IO.File]::ReadAllText($cfgPath)

$text = $text -replace '"DevMode":\s*false', '"DevMode": true'

$escaped = $dll -replace '\\', '\\\\'
$entry = '{ "$type": "Dalamud.Configuration.DevPluginLocationSettings, Dalamud", "Path": "' + $escaped + '", "IsEnabled": true, "Nickname": "FF14DiceBridge" }'
$pattern = '("DevPluginLoadLocations"\s*:\s*\{[\s\S]*?"\$values"\s*:\s*)\[\]'
if ($text -match $pattern) {
    $text = [regex]::Replace($text, $pattern, { param($m) $m.Groups[1].Value + '[' + $entry + ']' })
    [System.IO.File]::WriteAllText($cfgPath, $text, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host '已写入：DevMode=true，DevPluginLoadLocations 增加插件 DLL。' -ForegroundColor Green
}
else {
    Write-Warning 'DevPluginLoadLocations 不是空列表，没改动。请在 /xlsettings -> 开发者插件 里手动添加：'
    Write-Host "  $dll"
}

Write-Host '重开游戏后：/xlplugins -> Dev Tools -> 加载「FF14 骰子桥」。'
