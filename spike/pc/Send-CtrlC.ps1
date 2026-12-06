# 指定したプロセスのコンソールに Ctrl+C を送る（Start-Spike.ps1 から隠しウィンドウで呼ばれる）
# 自分のコンソールを手放して相手のコンソールにつなぐため、結果はファイルに書く
param(
    [Parameter(Mandatory = $true)][int]$TargetPid,
    [Parameter(Mandatory = $true)][string]$ResultFile
)

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class CtrlCSender {
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool FreeConsole();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint groupId);

    public static string Send(uint pid) {
        FreeConsole();
        if (!AttachConsole(pid)) return "AttachConsole failed: " + Marshal.GetLastWin32Error();
        SetConsoleCtrlHandler(IntPtr.Zero, true);   // 自分は Ctrl+C を無視する
        if (!GenerateConsoleCtrlEvent(0, 0)) return "GenerateConsoleCtrlEvent failed: " + Marshal.GetLastWin32Error();
        return "sent";
    }
}
'@

$result = [CtrlCSender]::Send([uint32]$TargetPid)
Set-Content -Path $ResultFile -Value $result -Encoding UTF8
