using System;
using System.Collections.Generic;
using System.Net;

namespace MadoCast.Engine
{
    public enum ConnectionEventKind
    {
        /// <summary>uxplay.exe が待ち受けを始めた（受信待ちになった）。</summary>
        ListeningStarted,

        /// <summary>iPhone からの接続ができた。</summary>
        Connected,

        /// <summary>接続が DisconnectGrace のあいだ続けて無かった。</summary>
        Disconnected,
    }

    public struct ConnectionEvent
    {
        public ConnectionEvent(ConnectionEventKind kind, IPAddress peer)
        {
            Kind = kind;
            Peer = peer;
        }

        public ConnectionEventKind Kind { get; }

        /// <summary>Connected・Disconnected のときの相手（iPhone）のアドレス。</summary>
        public IPAddress Peer { get; }
    }

    /// <summary>
    /// TCP 接続表から、uxplay.exe の待ち受け・接続・切断を判定する（内部設計 4 章「状態の判定」）。
    /// 表と時刻を受け取るだけの純粋なクラス。ログの文言には頼らない。
    /// </summary>
    public sealed class ConnectionTracker
    {
        public static readonly TimeSpan DefaultDisconnectGrace = TimeSpan.FromSeconds(1.5);

        private readonly int _processId;
        private readonly TimeSpan _disconnectGrace;
        private DateTime _lastSeen;

        public ConnectionTracker(int processId)
            : this(processId, DefaultDisconnectGrace)
        {
        }

        public ConnectionTracker(int processId, TimeSpan disconnectGrace)
        {
            _processId = processId;
            _disconnectGrace = disconnectGrace;
        }

        public bool IsListening { get; private set; }
        public bool IsConnected { get; private set; }
        public IPAddress Peer { get; private set; }

        /// <summary>表を 1 回読んだ結果を渡し、その時点で起きた変化を返す。</summary>
        public IReadOnlyList<ConnectionEvent> Update(IEnumerable<TcpEntry> entries, DateTime now)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));

            var events = new List<ConnectionEvent>();
            var listening = false;
            IPAddress peer = null;

            foreach (var e in entries)
            {
                if (e.ProcessId != _processId || !IsEnginePort(e.LocalPort)) continue;

                if (e.State == TcpState.Listen)
                {
                    listening = true;
                }
                else if (e.State == TcpState.Established && e.RemoteAddress != null)
                {
                    var remote = Normalize(e.RemoteAddress);
                    if (!IPAddress.IsLoopback(remote) && peer == null)
                    {
                        peer = remote;
                    }
                }
            }

            // 待ち受けは一度始まれば終わらない（uxplay.exe が終わるときはプロセスの終了で分かる）
            if (listening && !IsListening)
            {
                IsListening = true;
                events.Add(new ConnectionEvent(ConnectionEventKind.ListeningStarted, null));
            }

            if (peer != null)
            {
                _lastSeen = now;
                if (!IsConnected)
                {
                    IsConnected = true;
                    Peer = peer;
                    events.Add(new ConnectionEvent(ConnectionEventKind.Connected, peer));
                }
            }
            else if (IsConnected && now - _lastSeen >= _disconnectGrace)
            {
                IsConnected = false;
                events.Add(new ConnectionEvent(ConnectionEventKind.Disconnected, Peer));
                Peer = null;
            }

            return events;
        }

        internal static bool IsEnginePort(int port)
        {
            return port >= EngineArguments.BasePort && port <= EngineArguments.BasePort + 2;
        }

        /// <summary>IPv6 に包まれた IPv4（::ffff:192.168.0.10）を IPv4 に戻す。</summary>
        internal static IPAddress Normalize(IPAddress address)
        {
            return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        }
    }
}
