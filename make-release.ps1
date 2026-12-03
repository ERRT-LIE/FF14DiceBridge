<#
.SYNOPSIS
    组装最终发布包：插件 + 手册 + 脚本 + 本地仓库。

.DESCRIPTION
    产出 dist\FF14DiceBridge-<版本>-完整包.zip，解压后目录结构：
      README.md
      install.ps1 / setup-seadice-account.ps1 / diagnose.ps1 / enable-devplugin.ps1
      plugin\   ← 直接对应 installedPlugins\FF14DiceBridge\1.1.0.0\
      docs\     ← 操作手册 md / docx / pdf
      repo\     ← pluginmaster.json + FF14DiceBridge.zip + serve-repo.ps1
#>
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'
$version = '1.1.0.0'
$name = "FF14DiceBridge-$version"

Write-Host '[1/4] 打包插件…' -ForegroundColor Cyan
if ($SkipBuild) { & (Join-Path $root 'pack.ps1') -SkipBuild } else { & (Join-Path $root 'pack.ps1') }
# pack.ps1 是脚本，不会设置 $LASTEXITCODE；用产物是否存在来判断
$built = Get-ChildItem $dist -Filter 'FF14DiceBridge-*.zip' -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $built) { throw 'pack.ps1 没有产出 zip' }

$stage = Join-Path $dist 'stage'
if (-not (Test-Path (Join-Path $stage 'FF14DiceBridge.dll'))) { throw 'dist\stage 里没有 dll' }

Write-Host '[2/4] 组装发布目录…' -ForegroundColor Cyan
$release = Join-Path $dist 'release'
$pkg = Join-Path $release $name
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null

# 根目录脚本与说明
foreach ($f in @('README.md', 'install.ps1', 'setup-seadice-account.ps1', 'diagnose.ps1', 'enable-devplugin.ps1')) {
    $src = Join-Path $root $f
    if (-not (Test-Path $src)) { throw "缺少 $f" }
    Copy-Item $src $pkg -Force
}

# 插件本体
$pluginDir = Join-Path $pkg 'plugin'
New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
Get-ChildItem $stage -File | Where-Object { $_.Extension -in '.dll', '.json', '.pdb' } | ForEach-Object {
    Copy-Item $_.FullName $pluginDir -Force
}

# 手册
$docsSrc = Join-Path $root 'docs'
$docsDst = Join-Path $pkg 'docs'
New-Item -ItemType Directory -Force -Path $docsDst | Out-Null
foreach ($f in @('操作手册.md', 'FF14骰子桥-操作手册.docx', 'FF14骰子桥-操作手册.pdf')) {
    $src = Join-Path $docsSrc $f
    if (Test-Path $src) { Copy-Item $src $docsDst -Force }
    else { Write-Warning "缺少 $f，跳过" }
}

# 本地仓库
$repoDst = Join-Path $pkg 'repo'
New-Item -ItemType Directory -Force -Path $repoDst | Out-Null
Copy-Item (Join-Path $dist 'repo\pluginmaster.json') $repoDst -Force
Copy-Item (Join-Path $dist 'repo\FF14DiceBridge.zip') $repoDst -Force
Copy-Item (Join-Path $dist 'serve-repo.ps1') $repoDst -Force

Write-Host '[3/4] 打完整包…' -ForegroundColor Cyan
$zipPath = Join-Path $dist "$name-完整包.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path $pkg -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host '[4/4] 校验…' -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
$z.Entries | ForEach-Object { "  " + $_.FullName }
$z.Dispose()

Write-Host ''
Write-Host ("完整包：" + $zipPath + "  (" + [math]::Round((Get-Item $zipPath).Length / 1KB, 1) + " KB)") -ForegroundColor Green
