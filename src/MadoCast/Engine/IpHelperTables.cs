using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using MadoCast.Interop;

namespace MadoCast.Engine
{
    /// <summary>
    /// GetExtendedTcpTable / GetExtendedUdpTable で OS の表を読む（内部設計 4 章「状態の判定」、7 章 D-06）。
    /// 行の構造体は Marshal でずらしながら読む（MIB_TCPROW_OWNER_PID など）。
    /// </summary>
    public sealed class IpHelperTables : INetTables
    {
        // 各行の大きさ（バイト）
        private const int Tcp4RowSize = 24;  // state, localAddr, localPort, remoteAddr, remotePort, pid
        private const int Tcp6RowSize = 56;  // localAddr[16], scope, localPort, remoteAddr[16], scope, remotePort, state, pid
        private const int Udp4RowSize = 12;  // localAddr, localPort, pid
        private const int Udp6RowSize = 28;  // localAddr[16], scope, localPort, pid

        public IReadOnlyList<TcpEntry> GetTcpEntries()
        {
            var list = new List<TcpEntry>();
            Read(true, IpHelper.AfInet, IpHelper.TcpTableOwnerPidAll, Tcp4RowSize, p =>
            {
                list.Add(new TcpEntry(
                    Marshal.ReadInt32(p, 20),
                    ToState(Marshal.ReadInt32(p, 0)),
                    new IPAddress((uint)Marshal.ReadInt32(p, 4)),
                    ToPort(Marshal.ReadInt32(p, 8)),
                    new IPAddress((uint)Marshal.ReadInt32(p, 12)),
                    ToPort(Marshal.ReadInt32(p, 16))));
            });
            Read(true, IpHelper.AfInet6, IpHelper.TcpTableOwnerPidAll, Tcp6RowSize, p =>
            {
                list.Add(new TcpEntry(
                    Marshal.ReadInt32(p, 52),
                    ToState(Marshal.ReadInt32(p, 48)),
                    ReadIPv6(p, 0, Marshal.ReadInt32(p, 16)),
                    ToPort(Marshal.ReadInt32(p, 20)),
                    ReadIPv6(p, 24, Marshal.ReadInt32(p, 40)),
                    ToPort(Marshal.ReadInt32(p, 44))));
            });
            return list;
        }

        public IReadOnlyList<UdpEntry> GetUdpEntries()
        {
            var list = new List<UdpEntry>();
            Read(false, IpHelper.AfInet, IpHelper.UdpTableOwnerPid, Udp4RowSize, p =>
            {
                list.Add(new UdpEntry(
                    Marshal.ReadInt32(p, 8),
                    new IPAddress((uint)Marshal.ReadInt32(p, 0)),
                    ToPort(Marshal.ReadInt32(p, 4))));
            });
            Read(false, IpHelper.AfInet6, IpHelper.UdpTableOwnerPid, Udp6RowSize, p =>
            {
                list.Add(new UdpEntry(
                    Marshal.ReadInt32(p, 24),
                    ReadIPv6(p, 0, Marshal.ReadInt32(p, 16)),
                    ToPort(Marshal.ReadInt32(p, 20))));
            });
            return list;
        }

        private static void Read(bool tcp, int family, int tableClass, int rowSize, Action<IntPtr> readRow)
        {
            var size = 0;
            var buffer = IntPtr.Zero;
            try
            {
                // 表の大きさは呼ぶたびに変わるので、足りなければ取り直す
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    var result = tcp
                        ? IpHelper.GetExtendedTcpTable(buffer, ref size, false, family, tableClass, 0)
                        : IpHelper.GetExtendedUdpTable(buffer, ref size, false, family, tableClass, 0);
                    if (result == 0 && buffer != IntPtr.Zero)
                    {
                        var count = Marshal.ReadInt32(buffer);
                        // 先頭は件数（4 バイト）。行は 4 バイト境界に並ぶ
                        var row = IntPtr.Add(buffer, 4);
                        for (var i = 0; i < count; i++)
                        {
                            readRow(row);
                            row = IntPtr.Add(row, rowSize);
                        }
                        return;
                    }
                    if (result != 0 && result != IpHelper.ErrorInsufficientBuffer)
                    {
                        throw new Win32Exception((int)result);
                    }
                    if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                    size += 1024;
                    buffer = Marshal.AllocHGlobal(size);
                }
                throw new InvalidOperationException("接続表を読めませんでした（大きさが定まらない）。");
            }
            finally
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            }
        }

        private static IPAddress ReadIPv6(IntPtr row, int offset, int scopeId)
        {
            var bytes = new byte[16];
            Marshal.Copy(IntPtr.Add(row, offset), bytes, 0, 16);
            return new IPAddress(bytes, (uint)scopeId);
        }

        /// <summary>ポートは下位 16 ビットにネットワークバイト順で入っている。</summary>
        internal static int ToPort(int raw)
        {
            return ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);
        }

        private static TcpState ToState(int raw)
        {
            switch (raw)
            {
                case 1: return TcpState.Closed;
                case 2: return TcpState.Listen;
                case 5: return TcpState.Established;
                default: return TcpState.Other;
            }
        }
    }
}
