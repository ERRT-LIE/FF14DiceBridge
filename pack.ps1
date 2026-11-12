<#
.SYNOPSIS
    编译并把 FF14 骰子桥打包成可分发的插件包。

.DESCRIPTION
    产出：
      dist\FF14DiceBridge-<版本>.zip      —— 手动安装用（解开就是 installedPlugins 里那一层）
      dist\repo\FF14DiceBridge.zip        —— 本地仓库下载用（同样内容）
      dist\repo\pluginmaster.json         —— Dalamud 三方仓库清单
#>
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root 'src\FF14DiceBridge.csproj'
$out = Join-Path $root 'src\bin\Release'
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'stage'
$version = '1.0.0.0'

if (-not $SkipBuild) {
    Write-Host '[1/3] 编译…' -ForegroundColor Cyan
    & dotnet build $proj -c Release -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
}

$dll = Join-Path $out 'FF14DiceBridge.dll'
if (-not (Test-Path $dll)) { throw "找不到 $dll" }

Write-Host '[2/3] 收集文件…' -ForegroundColor Cyan
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

Copy-Item $dll $stage -Force
$pdb = Join-Path $out 'FF14DiceBridge.pdb'
if (Test-Path $pdb) { Copy-Item $pdb $stage -Force }
Copy-Item (Join-Path $root 'README.md') $stage -Force

# Dalamud 已安装插件的清单（LocalPluginManifest）：多几个字段，插件管理器读的就是它
$installedManifest = [ordered]@{
    Disabled              = $false
    Testing               = $false
    ScheduledForDeletion  = $false
    InstalledFromUrl      = ''
    WorkingPluginId       = '2d6eb280-1da8-4118-8f89-8e3aab5fb435'
    IsThirdParty          = $true
    Author                = 'local'
    Name                  = 'FF14 骰子桥'
    NameLoc               = $null
    Punchline             = '把海豹核心的骰子接进 FF14 聊天框'
    PunchlineLoc          = $null
    Description           = '连到海豹核心的 OneBot v11 反向 WS 端点，把游戏内以 . 开头的聊天转发给海豹，再把海豹的回复打回同一个频道。'
    DescriptionLoc        = $null
    Changelog             = $null
    Tags                  = @('dice', 'trpg')
    CategoryTags          = @('other')
    IsHide                = $false
    InternalName          = 'FF14DiceBridge'
    AssemblyVersion       = $version
    RepoUrl               = ''
    ApplicableVersion     = 'any'
    MinimumDalamudVersion = $null
    DalamudApiLevel       = 15
    DownloadCount         = 0
    LastUpdate            = 0
    DownloadLinkInstall   = $null
    DownloadLinkUpdate    = $null
    DownloadLinkTesting   = $null
    LoadRequiredState     = 0
    LoadSync              = $false
    LoadPriority          = 0
    CanUnloadAsync        = $false
    SupportsProfiles      = $true
    ImageUrls             = $null
    IconUrl               = ''
    AcceptsFeedback       = $false
    FeedbackMessage       = $null
    Dip17Channel          = $null
    TestingAssemblyVersion = $null
    TestingDalamudApiLevel = $null
    IsTestingExclusive    = $false
}
$installedManifest | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $stage 'FF14DiceBridge.json') -Encoding UTF8

Write-Host '[3/3] 打 zip…' -ForegroundColor Cyan
$repoDir = Join-Path $dist 'repo'
New-Item -ItemType Directory -Force -Path $repoDir | Out-Null

$zipPath = Join-Path $dist "FF14DiceBridge-$version.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
$files = Get-ChildItem $stage -File | ForEach-Object { $_.FullName }
Compress-Archive -Path $files -DestinationPath $zipPath -CompressionLevel Optimal

Copy-Item $zipPath (Join-Path $repoDir 'FF14DiceBridge.zip') -Force

Write-Host ''
Write-Host "插件包：$zipPath  ($([math]::Round((Get-Item $zipPath).Length / 1KB, 1)) KB)" -ForegroundColor Green
Get-ChildItem $stage -File | ForEach-Object { "  " + $_.Name + "  " + $_.Length }
Write-Host ''
Write-Host "手动安装：把 zip 解到  %APPDATA%\XIVLauncherCN\installedPlugins\FF14DiceBridge\$version\"
Write-Host '本地仓库：.\dist\serve-repo.ps1，然后 Dalamud 里添加 http://127.0.0.1:8000/pluginmaster.json'
