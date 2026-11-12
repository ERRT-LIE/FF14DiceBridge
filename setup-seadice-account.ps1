<#
.SYNOPSIS
    在海豹核心里一键建好 FF14 骰子桥要用的 OneBot v11 账号。

.DESCRIPTION
    走海豹 WebUI 的 /sd-api 接口：
      1. signin 拿 token（没设 UI 密码时用空密码即可）
      2. 查已有账号，避免重复创建
      3. addOnebot11ReverseWs 建「反向 WS（海豹做服务端）」账号
    建完海豹会立刻监听 <ReverseAddr>/ws，插件连上去就通了。

.EXAMPLE
    .\setup-seadice-account.ps1
    .\setup-seadice-account.ps1 -Password '你设的WebUI密码'
    .\setup-seadice-account.ps1 -Account 10086 -ReverseAddr '127.0.0.1:54132'
#>
param(
    [string]$SealApi = 'http://127.0.0.1:3211/sd-api',
    [string]$Password = '',
    [string]$Account = '10000',
    [string]$ReverseAddr = '127.0.0.1:54131'
)

$ErrorActionPreference = 'Stop'

function Invoke-SealApi {
    param([string]$Path, [string]$Method = 'Post', [string]$Body = 'null', [string]$Token)

    $headers = @{}
    if ($Token) { $headers['token'] = $Token }

    $params = @{
        Uri         = "$SealApi/$Path"
        Method      = $Method
        Headers     = $headers
        UseBasicParsing = $true
        TimeoutSec  = 20
    }
    if ($Method -eq 'Post') {
        $params['Body'] = $Body
        $params['ContentType'] = 'application/json'
    }

    return Invoke-WebRequest @params
}

Write-Host '[1/4] 连接海豹 WebUI…' -ForegroundColor Cyan
$signinBody = @{ password = $Password } | ConvertTo-Json -Compress
$signin = (Invoke-SealApi -Path 'signin' -Body $signinBody).Content | ConvertFrom-Json
$token = $signin.token
if (-not $token) { throw '拿不到 token，检查海豹是否在运行 / WebUI 端口是否 3211。' }
Write-Host "      token OK（长度 $($token.Length)）"

Write-Host '[2/4] 检查是否已有账号…' -ForegroundColor Cyan
$list = (Invoke-SealApi -Path 'im_connections/list' -Method 'Get' -Token $token).Content | ConvertFrom-Json
$existing = $list | Where-Object { $_.userId -eq "QQ:$Account" }
if ($existing) {
    Write-Host "      已存在 QQ:$Account，跳过创建" -ForegroundColor Yellow
}
else {
    Write-Host '[3/4] 创建 OneBot v11 反连账号…' -ForegroundColor Cyan
    $body = @{ account = $Account; reverseAddr = $ReverseAddr } | ConvertTo-Json -Compress
    $created = (Invoke-SealApi -Path 'im_connections/addOnebot11ReverseWs' -Body $body -Token $token).Content | ConvertFrom-Json
    Write-Host "      已创建：QQ:$Account  reverseUrl=$ReverseAddr"
}

Write-Host '[4/4] 校验…' -ForegroundColor Cyan
Start-Sleep -Seconds 2
$list2 = (Invoke-SealApi -Path 'im_connections/list' -Method 'Get' -Token $token).Content | ConvertFrom-Json
$ep = $list2 | Where-Object { $_.userId -eq "QQ:$Account" }
if (-not $ep) { throw "没查到 QQ:$Account，创建失败。" }

Write-Host "      账号: $($ep.userId)  protocol=$($ep.protocolType)  enable=$($ep.enable)"
Write-Host "      adapter: $($ep.adapter | ConvertTo-Json -Compress)"

$listen = Get-NetTCPConnection -LocalPort ([int]($ReverseAddr.Split(':')[-1])) -State Listen -ErrorAction SilentlyContinue
if ($listen) {
    Write-Host "      端口监听正常：$($ReverseAddr)" -ForegroundColor Green
}
else {
    Write-Warning "      $ReverseAddr 没在监听，检查 reverseAddr 是不是写成了 ws:// 开头的 URL（应该是 主机:端口）。"
}

Write-Host ''
Write-Host '完成。插件侧默认就连 ws://127.0.0.1:54131/ws。' -ForegroundColor Green
