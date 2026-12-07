using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MadoCast.Interop
{
    /// <summary>
    /// ウィンドウとモニターの操作。前回の位置を戻す（画面の外なら主ディスプレイの中央へ）、
    /// 2 つ目の起動で 1 つ目を前に出す、ログに GPU 名を書く、のために使う。
    /// </summary>
    internal static class User32
    {
        public const int AsfwAny = -1;  // ASFW_ANY: どのプロセスにも前面に出る権利を譲る

        private const uint MonitorDefaultToPrimary = 1;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const int DisplayDeviceAttachedToDesktop = 0x1;
        private const int DisplayDevicePrimary = 0x4;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AllowSetForegroundWindow(int processId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE info, uint flags);

        /// <summary>大きさとZ順を変えずに左上を動かす（ピクセル）。</summary>
        public static void MoveWindow(IntPtr hwnd, int left, int top)
        {
            SetWindowPos(hwnd, IntPtr.Zero, left, top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        /// <summary>全モニターの作業領域（タスクバーを除いた範囲。ピクセル）。</summary>
        public static List<RECT> WorkAreas()
        {
            var list = new List<RECT>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr hdc, ref RECT r, IntPtr d) =>
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(m, ref info)) list.Add(info.rcWork);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>主ディスプレイの作業領域。</summary>
        public static RECT PrimaryWorkArea()
        {
            var monitor = MonitorFromPoint(new POINT(), MonitorDefaultToPrimary);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(monitor, ref info);
            return info.rcWork;
        }

        /// <summary>デスクトップにつながっている表示アダプターの名前（GPU 名）。主ディスプレイのものを先に。</summary>
        public static List<string> DisplayAdapterNames()
        {
            var primary = new List<string>();
            var others = new List<string>();
            for (uint i = 0; i < 16; i++)
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & DisplayDeviceAttachedToDesktop) == 0 || string.IsNullOrWhiteSpace(dd.DeviceString)) continue;
                var target = (dd.StateFlags & DisplayDevicePrimary) != 0 ? primary : others;
                if (!primary.Contains(dd.DeviceString) && !others.Contains(dd.DeviceString)) target.Add(dd.DeviceString);
            }
            primary.AddRange(others);
            return primary;
        }
    }
}
