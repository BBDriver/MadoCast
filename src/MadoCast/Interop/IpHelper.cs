using System;
using System.Runtime.InteropServices;

namespace MadoCast.Interop
{
    /// <summary>OS の TCP・UDP の表を、持ち主のプロセス ID 付きで読む（管理者権限は要らない）。</summary>
    internal static class IpHelper
    {
        public const int AfInet = 2;
        public const int AfInet6 = 23;
        public const int TcpTableOwnerPidAll = 5;
        public const int UdpTableOwnerPid = 1;
        public const uint ErrorInsufficientBuffer = 122;

        [DllImport("iphlpapi.dll", SetLastError = false)]
        public static extern uint GetExtendedTcpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int addressFamily, int tableClass, uint reserved);

        [DllImport("iphlpapi.dll", SetLastError = false)]
        public static extern uint GetExtendedUdpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int addressFamily, int tableClass, uint reserved);
    }
}
