# 検証の前提を確かめる: ネットワークの種類、VPN、ポートの空き、Windows の予約ポート範囲
. (Join-Path $PSScriptRoot 'Common.ps1')

Write-Host '== ネットワークの種類（Private であること） ==' -ForegroundColor Cyan
Get-NetConnectionProfile | Format-Table InterfaceAlias, Name, NetworkCategory -AutoSize

Write-Host '== 稼働中のアダプター（VPN が混ざっていないか） ==' -ForegroundColor Cyan
Get-NetAdapter | Where-Object Status -eq 'Up' | Format-Table Name, InterfaceDescription -AutoSize

Write-Host "== ポート $($Ports[0])-$($Ports[-1]) / UDP 5353 の使用状況 ==" -ForegroundColor Cyan
$tcp = @(Get-NetTCPConnection -ErrorAction SilentlyContinue | Where-Object { $Ports -contains $_.LocalPort })
$udp = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | Where-Object { ($Ports + 5353) -contains $_.LocalPort })
foreach ($e in $tcp) {
    $p = Get-Process -Id $e.OwningProcess -ErrorAction SilentlyContinue
    'TCP {0,6}  {1}  {2}' -f $e.LocalPort, $e.State, $p.ProcessName
}
foreach ($e in $udp) {
    $p = Get-Process -Id $e.OwningProcess -ErrorAction SilentlyContinue
    'UDP {0,6}  {1}' -f $e.LocalPort, $p.ProcessName
}
if (($tcp + $udp).Count -eq 0) { Write-Host '使用中のものはありません' }
Write-Host '（UDP 5353 は Windows 自身や Chrome も使うことがあります。共存できるかは検証で確かめます）'

Write-Host '== Windows が予約しているポート範囲との重なり ==' -ForegroundColor Cyan
$hit = $false
foreach ($proto in 'tcp', 'udp') {
    $lines = netsh int ipv4 show excludedportrange protocol=$proto
    foreach ($l in $lines) {
        if ($l -match '^\s*(\d+)\s+(\d+)') {
            $s = [int]$Matches[1]; $e = [int]$Matches[2]
            if ($s -le $Ports[-1] -and $e -ge $Ports[0]) {
                Write-Host "$proto $s-$e が重なっています（ポート番号の変更が必要）" -ForegroundColor Red
                $hit = $true
            }
        }
    }
}
if (-not $hit) { Write-Host '重なりはありません' }
