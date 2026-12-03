<#
.SYNOPSIS
    带重试的 git 推送（本机到 github.com 的连接经常被重置，重试几次通常能过）。

.DESCRIPTION
    依次尝试推送分支；成功后可选用 -Tag 强制把某个 tag 指到当前 HEAD 再推。
    如果连续失败，多半是 DNS 被污染或需要开 Steam++（Watt Toolkit）加速。

.EXAMPLE
    .\push_retry.ps1
    .\push_retry.ps1 -Tag v1.1.0
#>
param(
    [string]$Remote = 'origin',
    [string]$Branch = 'main',
    [string]$Tag,
    [int]$Attempts = 5
)

$ErrorActionPreference = 'Continue'
$git = 'C:\Program Files\Git\cmd\git.exe'
$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Push-Location $repo

try {
    $pushed = $false
    for ($i = 1; $i -le $Attempts; $i++) {
        Write-Host "第 $i/$Attempts 次推送 $Branch …" -ForegroundColor Cyan
        & $git push $Remote $Branch
        if ($LASTEXITCODE -eq 0) { $pushed = $true; break }
        $wait = [math]::Min(3 * $i, 15)
        Write-Host "  失败，${wait}s 后重试" -ForegroundColor DarkYellow
        Start-Sleep -Seconds $wait
        ipconfig /flushdns | Out-Null
    }

    if (-not $pushed) {
        throw '分支推送失败。多半是 github.com 被解析到假 IP：开一下 Steam++（Watt Toolkit）再试，或手动改 hosts。'
    }

    if ($Tag) {
        Write-Host "强制更新 tag $Tag → 当前 HEAD" -ForegroundColor Cyan
        & $git tag -f $Tag | Out-Null
        for ($i = 1; $i -le $Attempts; $i++) {
            & $git push --force $Remote "refs/tags/$Tag"
            if ($LASTEXITCODE -eq 0) { break }
            Write-Host "  tag 推送失败，${i}0s 后重试" -ForegroundColor DarkYellow
            Start-Sleep -Seconds 5
        }
        if ($LASTEXITCODE -ne 0) { throw 'tag 推送失败' }
    }

    Write-Host '推送完成' -ForegroundColor Green
}
finally {
    Pop-Location
}
