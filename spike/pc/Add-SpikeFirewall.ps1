# 検証用のファイアウォール許可を登録する（管理者の PowerShell で実行）
# 製品版のインストーラーが登録するルールと同じ中身（内部設計書 10 章）にして、このルールだけでつながるかを確かめる
. (Join-Path $PSScriptRoot 'Common.ps1')

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host '管理者の PowerShell で実行してください' -ForegroundColor Red; exit 1 }

Get-NetFirewallRule -DisplayName 'MadoCast-Spike' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName 'MadoCast-Spike' -Direction Inbound -Action Allow -Profile Private `
    -Program $UxplayExe -Protocol TCP -LocalPort '38700-38702' | Out-Null
New-NetFirewallRule -DisplayName 'MadoCast-Spike' -Direction Inbound -Action Allow -Profile Private `
    -Program $UxplayExe -Protocol UDP -LocalPort @('38700-38702', '5353') | Out-Null
Write-Host "登録しました（プライベートのみ）: $UxplayExe"
