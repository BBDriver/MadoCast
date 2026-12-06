<#
  MadoCast 製造前検証: uxplay.exe を MadoCast と同じ引数・環境で起動し、
  待ち受け・接続・切断・映像ウィンドウ・出力行を時刻付きで記録する。

  実行中のキー操作
    M : 読み込み中の DLL を記録する（接続して 10 秒後にも自動で記録）
    Q : Ctrl+C で止める（MadoCast と同じ止め方。5 秒で止まらなければ強制終了）
    K : すぐ強制終了する
#>
param(
    [Parameter(Mandatory = $true)][string]$Scenario,
    [ValidateSet('d3d12', 'd3d11')][string]$Sink = 'd3d12',
    [switch]$H265,
    [switch]$Record,
    [string]$AudioSink = 'wasapisink',
    [string]$Name = 'MadoCast-Spike'
)

. (Join-Path $PSScriptRoot 'Common.ps1')

if (-not (Test-Path $UxplayExe)) {
    Write-Host "uxplay.exe が見つかりません: $UxplayExe" -ForegroundColor Red
    Write-Host 'GitHub Actions の成果物を spike\pc\engine に展開してください。'
    exit 1
}

$stamp    = Get-Date -Format 'yyyyMMdd_HHmmss'
$eventLog = Join-Path $LogDir "$Scenario-$stamp-events.log"
$outLog   = Join-Path $LogDir "$Scenario-$stamp-uxplay.log"

# 引数（内部設計書 4 章の対応表どおり）
$rcFile = Join-Path $WorkDir 'uxplayrc'
if (-not (Test-Path $rcFile)) { Set-Content -Path $rcFile -Value '' -Encoding ASCII }
$argList = @('-rc', "`"$rcFile`"", '-n', "`"$Name`"", '-nh', '-p', "$BasePort",
             '-fps', '60', '-s', '1920x1080@60', '-vsync', 'no',
             '-vs', "$($Sink)videosink", '-as', $AudioSink)
if ($H265)   { $argList += '-h265' }
# UxPlay は録画先を GStreamer の文字列（filesink location=...）に埋め込むため、
# パスの「\」がエスケープとして消え、空白でも切れる。製品と同じく、作業フォルダ（engine-home）
# からの相対名だけを渡し、終了後に rec フォルダへ移す
$recPrefix = "$Scenario-$stamp"
if ($Record) { $argList += @('-mp4', $recPrefix) }

$psi = New-Object Diagnostics.ProcessStartInfo
$psi.FileName = $UxplayExe
$psi.Arguments = ($argList -join ' ')
$psi.WorkingDirectory = $HomeDir
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$psi.StandardErrorEncoding = [Text.Encoding]::UTF8
$binDir = Join-Path $EngineDir 'bin'
$gstDir = Join-Path $EngineDir 'lib\gstreamer-1.0'
$psi.EnvironmentVariables['PATH'] = "$binDir;" + $env:SystemRoot + '\System32;' + $env:SystemRoot
$psi.EnvironmentVariables['HOME'] = $HomeDir
$psi.EnvironmentVariables['GST_PLUGIN_SYSTEM_PATH_1_0'] = $gstDir
$psi.EnvironmentVariables['GST_PLUGIN_PATH_1_0'] = $gstDir
$psi.EnvironmentVariables['GST_PLUGIN_SCANNER'] = (Join-Path $EngineDir 'libexec\gstreamer-1.0\gst-plugin-scanner.exe')
$psi.EnvironmentVariables['GST_REGISTRY_1_0'] = (Join-Path $WorkDir 'gst-registry.bin')

Write-Spike $eventLog "シナリオ: $Scenario  出力方式: $Sink  H.265: $H265  録画: $Record"
Write-Spike $eventLog "引数: $($psi.Arguments)"

$proc = New-Object Diagnostics.Process
$proc.StartInfo = $psi
[void]$proc.Start()
[SpikeHelper]::Attach($proc)
$startTime = Get-Date
Write-Spike $eventLog "uxplay.exe 起動 PID=$($proc.Id)"
Write-Host '--- M: DLL を記録 / Q: Ctrl+C で停止 / K: 強制終了 ---' -ForegroundColor Cyan

$listening = $false; $connectedPeers = @(); $lastSeen = $null; $windows = 0
$connectTime = $null; $autoSnapDone = $false; $stopRequested = $false
$lineTimes = New-Object Collections.Generic.List[DateTime]
$lastPoll = [DateTime]::MinValue
$snapCount = 0

function Save-Modules([string]$why) {
    $script:snapCount++
    $file = Join-Path $LogDir ("modules-{0}-{1}-{2}.txt" -f $Scenario, $stamp, $script:snapCount)
    try {
        (Get-Process -Id $proc.Id).Modules | ForEach-Object { $_.FileName } | Sort-Object -Unique | Set-Content -Path $file -Encoding UTF8
        Write-Spike $eventLog "DLL を記録しました（$why）: $file"
    } catch {
        Write-Spike $eventLog "DLL の記録に失敗: $($_.Exception.Message)"
    }
}

while ($true) {
    $item = $null
    while ([SpikeHelper]::Lines.TryDequeue([ref]$item)) {
        $lineTimes.Add($item.Time)
        $t = $item.Time.ToString('HH:mm:ss.fff')
        Add-Content -Path $outLog -Value "$t [$($item.Stream)] $($item.Text)" -Encoding UTF8
        Write-Host "$t [uxplay] $($item.Text)" -ForegroundColor DarkGray
    }

    if ($proc.HasExited) { break }

    $now = Get-Date
    if (($now - $lastPoll).TotalMilliseconds -ge 500) {
        $lastPoll = $now
        $tcp = @(Get-NetTCPConnection -OwningProcess $proc.Id -ErrorAction SilentlyContinue | Where-Object { $Ports -contains $_.LocalPort })
        $isListen = @($tcp | Where-Object { $_.State -eq 'Listen' }).Count -gt 0
        $peers = @($tcp | Where-Object { $_.State -eq 'Established' -and $_.RemoteAddress -notin @('127.0.0.1', '::1') } |
                   ForEach-Object { $_.RemoteAddress } | Sort-Object -Unique)

        if ($isListen -and -not $listening) {
            $listening = $true
            Write-Spike $eventLog ("待ち受け開始（起動から {0:N1} 秒）" -f ($now - $startTime).TotalSeconds)
        }
        if ($peers.Count -gt 0) {
            $lastSeen = $now
            if ($connectedPeers.Count -eq 0) {
                $connectTime = $now; $autoSnapDone = $false
                Write-Spike $eventLog "接続 検知: $($peers -join ', ')"
            }
            $connectedPeers = $peers
        } elseif ($connectedPeers.Count -gt 0 -and ($now - $lastSeen).TotalSeconds -ge 1.5) {
            Write-Spike $eventLog '切断 検知（接続が 1.5 秒続けて無い）'
            $connectedPeers = @(); $connectTime = $null
        }

        $w = [SpikeHelper]::VisibleWindows($proc.Id)
        if ($w.Count -ne $windows) {
            Write-Spike $eventLog ("映像ウィンドウ数 {0} → {1}  {2}" -f $windows, $w.Count, ($w -join ' / '))
            $windows = $w.Count
        }

        if ($connectTime -and -not $autoSnapDone -and ($now - $connectTime).TotalSeconds -ge 10) {
            Save-Modules '接続 10 秒後の自動記録'
            $autoSnapDone = $true
        }
    }

    if ([Console]::KeyAvailable) {
        $key = [Console]::ReadKey($true).Key
        if ($key -eq 'M') { Save-Modules '手動' }
        elseif ($key -eq 'Q' -and -not $stopRequested) {
            $stopRequested = $true
            Write-Spike $eventLog 'Ctrl+C を送ります'
            $resultFile = Join-Path $LogDir "ctrlc-$stamp.txt"
            Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -Wait -ArgumentList @(
                '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$(Join-Path $PSScriptRoot 'Send-CtrlC.ps1')`"",
                '-TargetPid', $proc.Id, '-ResultFile', "`"$resultFile`"")
            if (Test-Path $resultFile) { Write-Spike $eventLog ("Ctrl+C 送信結果: " + (Get-Content $resultFile -Raw).Trim()) }
            if (-not $proc.WaitForExit(5000)) {
                Write-Spike $eventLog '5 秒で止まらなかったので強制終了します'
                $proc.Kill()
            }
        }
        elseif ($key -eq 'K') {
            $stopRequested = $true
            Write-Spike $eventLog '強制終了します'
            $proc.Kill()
        }
    }
    Start-Sleep -Milliseconds 100
}

$proc.WaitForExit()
Start-Sleep -Milliseconds 500
$item = $null
while ([SpikeHelper]::Lines.TryDequeue([ref]$item)) {
    $lineTimes.Add($item.Time)
    Add-Content -Path $outLog -Value "$($item.Time.ToString('HH:mm:ss.fff')) [$($item.Stream)] $($item.Text)" -Encoding UTF8
}
$exitTime = $proc.ExitTime
if ($stopRequested) { $how = '停止操作による終了' } else { $how = '自分で終了（MadoCast から見ると異常終了）' }
Write-Spike $eventLog ("uxplay.exe 終了 コード={0}  {1}" -f $proc.ExitCode, $how)

# 出力のバッファ判定: 行の大半が終了直前の 1 秒に固まって届いていたら、溜めてから出している
$total = $lineTimes.Count
$late = @($lineTimes | Where-Object { ($exitTime - $_).TotalSeconds -le 1 -and ($exitTime - $_).TotalSeconds -ge -1 }).Count
Write-Spike $eventLog ("出力行 合計 {0} 行、うち終了前後 1 秒に届いた行 {1} 行" -f $total, $late)
if ($total -gt 0 -and $late / $total -gt 0.8 -and ((Get-Date) - $startTime).TotalSeconds -gt 10) {
    Write-Spike $eventLog '判定: 出力が溜められている可能性が高い → stdout のバッファ解除パッチが必要'
} else {
    Write-Spike $eventLog '判定: 出力はその都度届いている（行が来る時刻を uxplay.log で確認）'
}

if ($Record) {
    Get-ChildItem -Path $HomeDir -Filter "$recPrefix*.mp4" -ErrorAction SilentlyContinue |
        Move-Item -Destination $RecDir -Force
    $files = @(Get-ChildItem -Path $RecDir -Filter "$recPrefix*.mp4" -ErrorAction SilentlyContinue)
    if ($files.Count -eq 0) {
        Write-Spike $eventLog '録画ファイルが見つかりません'
    }
    foreach ($f in $files) {
        $r = Test-Mp4Moov $f.FullName
        Write-Spike $eventLog ("録画ファイル {0}  {1:N1}MB  moov={2}  ボックス: {3}" -f $f.Name, ($f.Length / 1MB), $r.HasMoov, $r.Boxes)
    }
}

Write-Host ''
Write-Host "記録: $eventLog" -ForegroundColor Cyan
Write-Host "出力: $outLog" -ForegroundColor Cyan
