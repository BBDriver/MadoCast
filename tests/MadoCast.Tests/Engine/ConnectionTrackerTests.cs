using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class ConnectionTrackerTests
    {
        private const int Pid = 1234;
        private static readonly DateTime T0 = new DateTime(2026, 12, 7, 2, 30, 0, DateTimeKind.Utc);
        private static readonly IPAddress IPhone = IPAddress.Parse("192.168.40.177");

        private static TcpEntry Listen(int port = 38701, int pid = Pid)
        {
            return new TcpEntry(pid, TcpState.Listen, IPAddress.Any, port, IPAddress.Any, 0);
        }

        private static TcpEntry Established(IPAddress remote, int localPort = 38701, int pid = Pid)
        {
            return new TcpEntry(pid, TcpState.Established, IPAddress.Parse("192.168.40.196"), localPort, remote, 50000);
        }

        private static ConnectionEventKind[] Kinds(IEnumerable<ConnectionEvent> events)
        {
            return events.Select(e => e.Kind).ToArray();
        }

        [TestMethod]
        public void NothingYet_NoEvents()
        {
            var t = new ConnectionTracker(Pid);

            Assert.AreEqual(0, t.Update(new TcpEntry[0], T0).Count);
            Assert.IsFalse(t.IsListening);
        }

        [DataTestMethod]
        [DataRow(38700)]
        [DataRow(38701)]
        [DataRow(38702)]
        public void ListenOnAnyEnginePort_StartsListeningOnce(int port)
        {
            var t = new ConnectionTracker(Pid);

            CollectionAssert.AreEqual(new[] { ConnectionEventKind.ListeningStarted }, Kinds(t.Update(new[] { Listen(port) }, T0)));
            Assert.AreEqual(0, t.Update(new[] { Listen(port) }, T0.AddSeconds(1)).Count, "2 回目は知らせない");
            Assert.IsTrue(t.IsListening);
        }

        [TestMethod]
        public void ListenByOtherProcessOrPort_IsIgnored()
        {
            var t = new ConnectionTracker(Pid);

            var events = t.Update(new[] { Listen(38701, pid: 999), Listen(7000), Listen(38703) }, T0);

            Assert.AreEqual(0, events.Count);
        }

        [TestMethod]
        public void Connect_ThenDisconnectAfterGrace()
        {
            var t = new ConnectionTracker(Pid);
            t.Update(new[] { Listen() }, T0);

            var connected = t.Update(new[] { Listen(), Established(IPhone) }, T0.AddSeconds(3));
            CollectionAssert.AreEqual(new[] { ConnectionEventKind.Connected }, Kinds(connected));
            Assert.AreEqual(IPhone, connected[0].Peer);
            Assert.AreEqual(IPhone, t.Peer);

            // 切れてから 1.5 秒未満は、まだ接続中とみなす
            Assert.AreEqual(0, t.Update(new[] { Listen() }, T0.AddSeconds(3.5)).Count);
            Assert.AreEqual(0, t.Update(new[] { Listen() }, T0.AddSeconds(4.0)).Count);
            Assert.IsTrue(t.IsConnected);

            var disconnected = t.Update(new[] { Listen() }, T0.AddSeconds(4.5));
            CollectionAssert.AreEqual(new[] { ConnectionEventKind.Disconnected }, Kinds(disconnected));
            Assert.AreEqual(IPhone, disconnected[0].Peer);
            Assert.IsFalse(t.IsConnected);
            Assert.IsNull(t.Peer);
        }

        [TestMethod]
        public void ShortGap_IsNotADisconnect()
        {
            var t = new ConnectionTracker(Pid);
            t.Update(new[] { Listen(), Established(IPhone) }, T0);

            Assert.AreEqual(0, t.Update(new[] { Listen() }, T0.AddSeconds(1)).Count);
            Assert.AreEqual(0, t.Update(new[] { Listen(), Established(IPhone) }, T0.AddSeconds(1.4)).Count, "1.5 秒以内に戻れば続けて接続中");
            Assert.AreEqual(0, t.Update(new[] { Listen() }, T0.AddSeconds(2.5)).Count, "最後に見えた時刻から数え直す");
            Assert.AreEqual(ConnectionEventKind.Disconnected, t.Update(new[] { Listen() }, T0.AddSeconds(2.9)).Single().Kind);
        }

        [TestMethod]
        public void Reconnect_AfterDisconnect_IsConnectedAgain()
        {
            // 製造前の検証 S1: ミラーリングを止めてもう一度つなぐ
            var t = new ConnectionTracker(Pid);
            t.Update(new[] { Listen(), Established(IPhone) }, T0);
            t.Update(new[] { Listen() }, T0.AddSeconds(2));

            var again = t.Update(new[] { Listen(), Established(IPhone) }, T0.AddSeconds(3));

            CollectionAssert.AreEqual(new[] { ConnectionEventKind.Connected }, Kinds(again));
        }

        [TestMethod]
        public void ListenAndConnect_InSameRead_AreBothReportedInOrder()
        {
            var t = new ConnectionTracker(Pid);

            var events = t.Update(new[] { Listen(), Established(IPhone) }, T0);

            CollectionAssert.AreEqual(new[] { ConnectionEventKind.ListeningStarted, ConnectionEventKind.Connected }, Kinds(events));
        }

        [TestMethod]
        public void LoopbackConnections_AreNotIPhone()
        {
            var t = new ConnectionTracker(Pid);

            var events = t.Update(new[]
            {
                Listen(),
                Established(IPAddress.Loopback),
                Established(IPAddress.IPv6Loopback),
                Established(IPAddress.Parse("::ffff:127.0.0.1")),
            }, T0);

            CollectionAssert.AreEqual(new[] { ConnectionEventKind.ListeningStarted }, Kinds(events));
        }

        [TestMethod]
        public void IPv6Peer_IsAccepted()
        {
            // 製造前の検証では IPv6 でつながることもあった
            var t = new ConnectionTracker(Pid);
            var v6 = IPAddress.Parse("2405:1200:512b:4b00::19");

            var events = t.Update(new[] { Listen(), Established(v6) }, T0);

            Assert.AreEqual(v6, events.Last().Peer);
        }

        [TestMethod]
        public void IPv4MappedPeer_IsReportedAsIPv4()
        {
            var t = new ConnectionTracker(Pid);

            var events = t.Update(new[] { Listen(), Established(IPAddress.Parse("::ffff:192.168.40.177")) }, T0);

            Assert.AreEqual(IPhone, events.Last().Peer);
        }

        [TestMethod]
        public void ConnectionsOfOtherProcessesOrPorts_AreIgnored()
        {
            var t = new ConnectionTracker(Pid);

            var events = t.Update(new[] { Listen(), Established(IPhone, pid: 999), Established(IPhone, localPort: 443) }, T0);

            CollectionAssert.AreEqual(new[] { ConnectionEventKind.ListeningStarted }, Kinds(events));
        }
    }
}
