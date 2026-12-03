<#
.SYNOPSIS
    部署 FF14 骰子桥到国服卫月（XIVLauncherCN）。

.DESCRIPTION
    优先用发布包里现成的 DLL（plugin\FF14DiceBridge.dll）；
    如果是源码目录，会先 dotnet build 再取 bin\Release 的产物。
    复制到 installedPlugins（登录自动加载）和 devPlugins（开发用）。
    不需要改 dalamudConfig.json，也不需要开开发者模式。
#>
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$version = '1.1.0.0'

# 1) 找 DLL：发布包 > 编译产物 > dist\stage
$packed = Join-Path $root 'plugin'
$buildOut = Join-Path $root 'src\bin\Release'
$stage = Join-Path $root 'dist\stage'

if (Test-Path (Join-Path $packed 'FF14DiceBridge.dll')) {
    $source = $packed
    Write-Host '[1/2] 使用发布包里的插件文件' -ForegroundColor Cyan
}
else {
    if (-not $SkipBuild -and (Test-Path (Join-Path $root 'src\FF14DiceBridge.csproj'))) {
        Write-Host '[1/2] 编译…' -ForegroundColor Cyan
        & dotnet build (Join-Path $root 'src\FF14DiceBridge.csproj') -c Release -v q --nologo
        if ($LASTEXITCODE -ne 0) { throw '编译失败' }
    }

    if (Test-Path (Join-Path $buildOut 'FF14DiceBridge.dll')) { $source = $buildOut }
    elseif (Test-Path (Join-Path $stage 'FF14DiceBridge.dll')) { $source = $stage }
    else { throw '找不到 FF14DiceBridge.dll（发布包没解压全，或编译失败）' }
}

$dll = Join-Path $source 'FF14DiceBridge.dll'
$manifest = Join-Path $source 'FF14DiceBridge.json'
if (-not (Test-Path $manifest)) {
    $manifest = Join-Path $root 'dist\stage\FF14DiceBridge.json'
}
if (-not (Test-Path $manifest)) { throw "找不到插件清单 FF14DiceBridge.json" }

$targets = @(
    (Join-Path $env:APPDATA "XIVLauncherCN\installedPlugins\FF14DiceBridge\$version"),
    (Join-Path $env:APPDATA 'XIVLauncherCN\devPlugins\FF14DiceBridge')
)

Write-Host '[2/2] 复制…' -ForegroundColor Cyan
foreach ($dst in $targets) {
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    Copy-Item $dll $dst -Force
    Copy-Item $manifest $dst -Force
    $pdb = Join-Path $source 'FF14DiceBridge.pdb'
    if (Test-Path $pdb) { Copy-Item $pdb $dst -Force }
    Write-Host "  -> $dst"
}

Write-Host ''
Write-Host '重启游戏即可，插件会自动加载；游戏里 /dicebridge 看状态。' -ForegroundColor Green
Write-Host '第一次用记得先跑 .\setup-seadice-account.ps1 建好海豹账号，出问题跑 .\diagnose.ps1。'
