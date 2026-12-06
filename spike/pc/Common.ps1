# 検証スクリプト共通の設定と部品（Windows PowerShell 5.1 で動く書き方）

$Script:SpikeRoot  = $PSScriptRoot
$Script:EngineDir  = Join-Path $SpikeRoot 'engine'
$Script:WorkDir    = Join-Path $SpikeRoot 'work'
$Script:LogDir     = Join-Path $WorkDir  'logs'
$Script:HomeDir    = Join-Path $WorkDir  'engine-home'
$Script:RecDir     = Join-Path $WorkDir  'rec'
$Script:UxplayExe  = Join-Path $EngineDir 'bin\uxplay.exe'
$Script:BasePort   = 38700
$Script:Ports      = 38700..38702

foreach ($d in @($WorkDir, $LogDir, $HomeDir, $RecDir)) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
}

if (-not ('SpikeHelper' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public class SpikeLine {
    public DateTime Time;
    public string Stream;
    public string Text;
}

public static class SpikeHelper {
    public static ConcurrentQueue<SpikeLine> Lines = new ConcurrentQueue<SpikeLine>();

    public static void Attach(Process p) {
        p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) {
            if (e.Data != null) Lines.Enqueue(new SpikeLine { Time = DateTime.Now, Stream = "out", Text = e.Data });
        };
        p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) {
            if (e.Data != null) Lines.Enqueue(new SpikeLine { Time = DateTime.Now, Stream = "err", Text = e.Data });
        };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
    }

    private delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

    public static string[] VisibleWindows(int pid) {
        List<string> list = new List<string>();
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint wp;
            GetWindowThreadProcessId(h, out wp);
            if (wp == (uint)pid && IsWindowVisible(h)) {
                StringBuilder sb = new StringBuilder(256);
                GetWindowText(h, sb, 256);
                list.Add(sb.ToString());
            }
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }
}
'@
}

function Write-Spike {
    param([string]$Path, [string]$Message, [DateTime]$Time = (Get-Date))
    $line = '{0} {1}' -f $Time.ToString('HH:mm:ss.fff'), $Message
    Add-Content -Path $Path -Value $line -Encoding UTF8
    Write-Host $line
}

function Test-Mp4Moov {
    # mp4 の最上位ボックスを順にたどり、moov（目次）があるか調べる。無ければ再生できない壊れたファイル
    param([string]$Path)
    $fs = [IO.File]::OpenRead($Path)
    try {
        $len = $fs.Length; $pos = [int64]0; $types = @()
        $buf = New-Object byte[] 16
        while ($pos -lt $len) {
            $fs.Position = $pos
            if ($fs.Read($buf, 0, 8) -lt 8) { break }
            $size = ([uint64]$buf[0] -shl 24) -bor ([uint64]$buf[1] -shl 16) -bor ([uint64]$buf[2] -shl 8) -bor [uint64]$buf[3]
            $type = [Text.Encoding]::ASCII.GetString($buf, 4, 4)
            if ($size -eq 1) {
                if ($fs.Read($buf, 8, 8) -lt 8) { break }
                $size = [uint64]0
                for ($i = 8; $i -lt 16; $i++) { $size = ($size -shl 8) -bor [uint64]$buf[$i] }
            } elseif ($size -eq 0) {
                $size = [uint64]($len - $pos)
            }
            if ($size -lt 8) { break }
            $types += $type
            $pos += [int64]$size
        }
        return [pscustomobject]@{ HasMoov = ($types -contains 'moov'); Boxes = ($types -join ',') }
    } finally {
        $fs.Close()
    }
}
