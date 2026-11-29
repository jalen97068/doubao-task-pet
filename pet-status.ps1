# 给豆包桌宠发一条状态
#
# 用法：
#   .\pet-status.ps1 running -Id chat-A
#   .\pet-status.ps1 done    -Id chat-A
#   .\pet-status.ps1 ack     -Id chat-A
#   .\pet-status.ps1 error   -Id chat-A
#   .\pet-status.ps1 clear
#   .\pet-status.ps1 status
#
# 端口从 exe 同目录的 config.json 读取，读不到就用 8765。

param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('running', 'done', 'ack', 'error', 'clear', 'status')]
    [string]$Action,

    [string]$Id = '',
    [string]$Text = '',
    [int]$Duration = 0
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$port = 8765
$cfgPath = Join-Path $root 'config.json'
if (Test-Path -LiteralPath $cfgPath) {
    try { $port = [int](Get-Content -LiteralPath $cfgPath -Raw | ConvertFrom-Json).port } catch { }
}
$base = "http://127.0.0.1:$port/"

try {
    if ($Action -eq 'status') {
        $r = Invoke-RestMethod -Uri ($base + 'status') -Method Get -TimeoutSec 5
        "{0}  running={1} done={2} port={3}" -f $r.state, $r.running, $r.done, $r.port
        return
    }

    $body = @{ status = $Action }
    if ($Id) { $body.id = $Id }
    if ($Text) { $body.text = $Text }
    if ($Duration -gt 0) { $body.duration = $Duration }

    $json = $body | ConvertTo-Json -Compress
    $r = Invoke-RestMethod -Uri $base -Method Post -Body $json -TimeoutSec 5 `
        -ContentType 'application/json; charset=utf-8'
    "{0}  running={1} done={2}" -f $r.action, $r.running, $r.done
}
catch {
    Write-Error ("连不上桌宠（127.0.0.1:{0}）。先双击运行 DoubaoPet.exe。" -f $port)
    exit 1
}
