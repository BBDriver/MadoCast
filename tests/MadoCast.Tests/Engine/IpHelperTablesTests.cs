using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    /// <summary>本物の OS の表を読む結合テスト。自分で開いたソケットが、正しい PID・ポート・状態で見えるか。</summary>
    [TestClass]
    public class IpHelperTablesTests
    {
        private static readonly int Self = Process.GetCurrentProcess().Id;

        [TestMethod]
        public void TcpListenAndEstablished_IPv4_AreVisible()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                using (var client = new TcpClient())
                {
                    client.Connect(IPAddress.Loopback, port);
                    using (var server = listener.AcceptTcpClient())
                    {
                        var clientPort = ((IPEndPoint)client.Client.LocalEndPoint).Port;
                        var entries = new IpHelperTables().GetTcpEntries().Where(e => e.ProcessId == Self).ToList();

                        Assert.IsTrue(entries.Any(e => e.State == TcpState.Listen && e.LocalPort == port && e.LocalAddress.Equals(IPAddress.Loopback)), "待ち受け");
                        var accepted = entries.Single(e => e.State == TcpState.Established && e.LocalPort == port);
                        Assert.AreEqual(IPAddress.Loopback, accepted.RemoteAddress);
                        Assert.AreEqual(clientPort, accepted.RemotePort);
                    }
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        [TestMethod]
        public void TcpListen_IPv6_IsVisible()
        {
            if (!Socket.OSSupportsIPv6) Assert.Inconclusive("IPv6 が無い");

            var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var entries = new IpHelperTables().GetTcpEntries();

                Assert.IsTrue(entries.Any(e => e.ProcessId == Self && e.State == TcpState.Listen && e.LocalPort == port
                    && e.LocalAddress.Equals(IPAddress.IPv6Loopback)));
            }
            finally
            {
                listener.Stop();
            }
        }

        [TestMethod]
        public void Udp_IPv4AndIPv6_AreVisible()
        {
            using (var v4 = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            using (var v6 = Socket.OSSupportsIPv6 ? new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, 0)) : null)
            {
                var entries = new IpHelperTables().GetUdpEntries().Where(e => e.ProcessId == Self).ToList();

                var p4 = ((IPEndPoint)v4.Client.LocalEndPoint).Port;
                Assert.IsTrue(entries.Any(e => e.LocalPort == p4 && e.LocalAddress.Equals(IPAddress.Loopback)));
                if (v6 != null)
                {
                    var p6 = ((IPEndPoint)v6.Client.LocalEndPoint).Port;
                    Assert.IsTrue(entries.Any(e => e.LocalPort == p6 && e.LocalAddress.Equals(IPAddress.IPv6Loopback)));
                }
            }
        }

        [DataTestMethod]
        [DataRow(0x2C97, 38700)]   // 38700 = 0x972C をネットワークバイト順で格納した値
        [DataRow(0x5000, 80)]
        [DataRow(0x7FFF2C97, 38700)] // 上位 16 ビットのごみは無視する
        public void ToPort_ConvertsNetworkByteOrder(int raw, int expected)
        {
            Assert.AreEqual(expected, IpHelperTables.ToPort(raw));
        }
    }
}
