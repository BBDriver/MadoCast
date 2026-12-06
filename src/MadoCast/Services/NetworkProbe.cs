using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using MadoCast.Engine;
using MadoCast.Interop;

namespace MadoCast.Services
{
    public enum NetworkCategory
    {
        Public,
        Private,
        Domain,
    }

    /// <summary>つながっているネットワーク 1 つ（Network List Manager の 1 件）。</summary>
    public sealed class NetworkInfo
    {
        public NetworkInfo(string name, NetworkCategory category)
        {
            Name = name ?? "";
            Category = category;
        }

        public string Name { get; }
        public NetworkCategory Category { get; }
    }

    /// <summary>ネットワークのいまの様子。</summary>
    public sealed class NetworkSnapshot
    {
        public NetworkSnapshot(bool hasLan, IReadOnlyList<NetworkInfo> networks)
        {
            HasLan = hasLan;
            Networks = networks;
        }

        /// <summary>稼働中の Wi-Fi か有線 LAN が IPv4 アドレスを持っている（D-01）。</summary>
        public bool HasLan { get; }

        /// <summary>つながっているネットワークの種類。読めなかったときは null。</summary>
        public IReadOnlyList<NetworkInfo> Networks { get; }
    }

    /// <summary>
    /// 「開始」時のネットワーク確認（M-W01・M-W02）。接続診断の D-01・D-02 も同じ判定を使う（内部設計 7 章）。
    /// </summary>
    public sealed class NetworkProbe : INetworkStatus
    {
        private readonly Action<string> _log;

        public NetworkProbe(Action<string> log = null)
        {
            _log = log ?? (_ => { });
        }

        public NetworkStatus Check()
        {
            return Evaluate(Read());
        }

        /// <summary>未接続 → Disconnected、パブリックが 1 つでもあれば Public、それ以外は Private。種類が読めなければ止めない。</summary>
        public static NetworkStatus Evaluate(NetworkSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (!snapshot.HasLan) return NetworkStatus.Disconnected;
            if (snapshot.Networks != null && snapshot.Networks.Any(n => n.Category == NetworkCategory.Public))
            {
                return NetworkStatus.Public;
            }
            return NetworkStatus.Private;
        }

        public NetworkSnapshot Read()
        {
            var hasLan = HasLanAddress();
            IReadOnlyList<NetworkInfo> networks = null;
            try
            {
                networks = NetworkList.GetConnectedNetworks()
                    .Select(n => new NetworkInfo(n.Key, ToCategory(n.Value)))
                    .ToList();
            }
            catch (Exception ex)
            {
                _log("ネットワークの種類を読めなかった: " + ex.Message);
            }
            return new NetworkSnapshot(hasLan, networks);
        }

        private static NetworkCategory ToCategory(int value)
        {
            switch (value)
            {
                case 1: return NetworkCategory.Private;
                case 2: return NetworkCategory.Domain;
                default: return NetworkCategory.Public;
            }
        }

        private static bool HasLanAddress()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Any(nic =>
                nic.OperationalStatus == OperationalStatus.Up
                && (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                    || nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                    || nic.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet
                    || nic.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT)
                && nic.GetIPProperties().UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork));
        }
    }
}
