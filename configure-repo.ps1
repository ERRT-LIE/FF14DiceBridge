<#
.SYNOPSIS
    把仓库里的 GitHub 占位符替换成真实的 用户名/仓库名。

.DESCRIPTION
    会改两个地方：
      repo.json —— Author、RepoUrl、DownloadLink*
      README.md —— 安装说明里的仓库地址

.EXAMPLE
    .\configure-repo.ps1 -Owner yourname -Repo FF14DiceBridge
#>
param(
    [Parameter(Mandatory = $true)][string]$Owner,
    [Parameter(Mandatory = $true)][string]$Repo
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

$files = @(
    (Join-Path $root 'repo.json'),
    (Join-Path $root 'README.md')
)

foreach ($f in $files) {
    if (-not (Test-Path $f)) { Write-Warning "跳过不存在的 $f"; continue }
    $text = [System.IO.File]::ReadAllText($f)
    $text = $text.Replace('__OWNER__', $Owner).Replace('__REPO__', $Repo)
    [System.IO.File]::WriteAllText($f, $text, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "  已更新 $(Split-Path $f -Leaf)" -ForegroundColor Green
}

Write-Host ''
Write-Host "仓库地址：https://github.com/$Owner/$Repo" -ForegroundColor Cyan
Write-Host "Dalamud 仓库地址（给用户加）：https://raw.githubusercontent.com/$Owner/$Repo/main/repo.json"
Write-Host ''
Write-Host '接下来：'
Write-Host "  git init; git add .; git commit -m 'init'; git branch -M main"
Write-Host "  git remote add origin https://github.com/$Owner/$Repo.git"
Write-Host '  git push -u origin main'
Write-Host '  git tag v1.0.0; git push origin v1.0.0     # 触发 release 工作流'
