# 検証用のファイアウォール許可を消す（管理者の PowerShell で実行）
Get-NetFirewallRule -DisplayName 'MadoCast-Spike' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
# 検証中に Windows の確認画面で許可した場合のルールもまとめて消す
Get-NetFirewallApplicationFilter -Program '*\spike\pc\engine\bin\uxplay.exe' -ErrorAction SilentlyContinue | Get-NetFirewallRule | Remove-NetFirewallRule
Write-Host '検証用のルールを消しました'
