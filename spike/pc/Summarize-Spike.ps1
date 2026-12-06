# 記録した DLL の一覧を合わせて runtime-files.txt（同梱ファイルの実測一覧）を作り、容量を計算する
. (Join-Path $PSScriptRoot 'Common.ps1')

$snaps = @(Get-ChildItem -Path $LogDir -Filter 'modules-*.txt' -ErrorAction SilentlyContinue)
if ($snaps.Count -eq 0) { Write-Host 'DLL の記録がありません。先に Start-Spike.ps1 で接続してください。' -ForegroundColor Red; exit 1 }

$engineFull = (Resolve-Path $EngineDir).Path.TrimEnd('\') + '\'
$used = New-Object 'Collections.Generic.SortedSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($s in $snaps) {
    foreach ($line in Get-Content $s.FullName -Encoding UTF8) {
        if ($line.StartsWith($engineFull, [StringComparison]::OrdinalIgnoreCase)) {
            [void]$used.Add($line.Substring($engineFull.Length))
        }
    }
}
# プラグイン一覧を作り直すときに使う gst-plugin-scanner は uxplay.exe の外で動くため、必ず加える
[void]$used.Add('libexec\gstreamer-1.0\gst-plugin-scanner.exe')

$outFile = Join-Path $WorkDir 'runtime-files.txt'
$used | Set-Content -Path $outFile -Encoding UTF8

$usedBytes = 0
foreach ($rel in $used) { $usedBytes += (Get-Item (Join-Path $EngineDir $rel)).Length }
$fullBytes = (Get-ChildItem -Path $EngineDir -Recurse -File | Measure-Object Length -Sum).Sum
$plugins = @($used | Where-Object { $_ -like 'lib\gstreamer-1.0\*' })

$summary = @(
    "記録したファイル数: $($snaps.Count)（$(@($snaps | ForEach-Object { $_.Name }) -join ', ')）"
    ('実測一覧のファイル数: {0}（うち GStreamer プラグイン {1}）' -f $used.Count, $plugins.Count)
    ('実測一覧の合計: {0:N1} MB' -f ($usedBytes / 1MB))
    ('検証用 engine 全体: {0:N1} MB' -f ($fullBytes / 1MB))
    '目標 200MB・上限 300MB（MadoCast.exe 分は 1MB 未満の見込み）'
    ''
    '使っているプラグイン:'
) + ($plugins | ForEach-Object { '  ' + $_ }) + @(
    ''
    '大きいファイル 15 件:'
) + ($used | ForEach-Object { Get-Item (Join-Path $EngineDir $_) } | Sort-Object Length -Descending | Select-Object -First 15 |
     ForEach-Object { '  {0,8:N1} MB  {1}' -f ($_.Length / 1MB), $_.Name })

$summaryFile = Join-Path $WorkDir 'spike-summary.txt'
$summary | Set-Content -Path $summaryFile -Encoding UTF8
$summary | ForEach-Object { Write-Host $_ }
Write-Host ''
Write-Host "一覧: $outFile" -ForegroundColor Cyan
Write-Host "まとめ: $summaryFile" -ForegroundColor Cyan
