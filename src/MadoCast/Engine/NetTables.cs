using System.Collections.Generic;
using System.Net;

namespace MadoCast.Engine
{
    /// <summary>TCP の状態（MIB_TCP_STATE のうち使うもの）。</summary>
    public enum TcpState
    {
        Other = 0,
        Closed = 1,
        Listen = 2,
        Established = 5,
    }

    /// <summary>OS の TCP 接続表の 1 行。</summary>
    public struct TcpEntry
    {
        public TcpEntry(int processId, TcpState state, IPAddress localAddress, int localPort, IPAddress remoteAddress, int remotePort)
        {
            ProcessId = processId;
            State = state;
            LocalAddress = localAddress;
            LocalPort = localPort;
            RemoteAddress = remoteAddress;
            RemotePort = remotePort;
        }

        public int ProcessId { get; }
        public TcpState State { get; }
        public IPAddress LocalAddress { get; }
        public int LocalPort { get; }
        public IPAddress RemoteAddress { get; }
        public int RemotePort { get; }
    }

    /// <summary>OS の UDP 表の 1 行。</summary>
    public struct UdpEntry
    {
        public UdpEntry(int processId, IPAddress localAddress, int localPort)
        {
            ProcessId = processId;
            LocalAddress = localAddress;
            LocalPort = localPort;
        }

        public int ProcessId { get; }
        public IPAddress LocalAddress { get; }
        public int LocalPort { get; }
    }

    /// <summary>TCP・UDP の表（IPv4 と IPv6 の両方）を読む。単体テストでは偽物に差し替える。</summary>
    public interface INetTables
    {
        IReadOnlyList<TcpEntry> GetTcpEntries();
        IReadOnlyList<UdpEntry> GetUdpEntries();
    }
}
