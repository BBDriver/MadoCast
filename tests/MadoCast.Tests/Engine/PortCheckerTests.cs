using System.Linq;
using System.Net;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class PortCheckerTests
    {
        private static TcpEntry Tcp(int pid, TcpState state, int port)
        {
            return new TcpEntry(pid, state, IPAddress.Any, port, IPAddress.Any, 0);
        }

        private static UdpEntry Udp(int pid, int port)
        {
            return new UdpEntry(pid, IPAddress.Any, port);
        }

        [TestMethod]
        public void FreePorts_NoConflicts()
        {
            var result = PortChecker.FindConflicts(
                new[] { Tcp(10, TcpState.Listen, 443), Tcp(10, TcpState.Listen, 38703) },
                new[] { Udp(10, 5353), Udp(11, 5353) },
                null);

            Assert.AreEqual(0, result.Count, "UDP 5353 は共有できるので衝突に数えない");
        }

        [TestMethod]
        public void OtherProcessListening_IsConflict()
        {
            var result = PortChecker.FindConflicts(
                new[] { Tcp(4321, TcpState.Listen, 38701), Tcp(4321, TcpState.Listen, 38701) },
                new[] { Udp(4321, 38700) },
                null);

            CollectionAssert.AreEqual(new[] { "TCP 38701 (PID 4321)", "UDP 38700 (PID 4321)" },
                result.Select(c => c.ToString()).ToArray(), "IPv4 と IPv6 で同じ行が 2 つあっても 1 つにまとめる");
        }

        [TestMethod]
        public void OwnEngine_IsNotConflict()
        {
            var result = PortChecker.FindConflicts(
                new[] { Tcp(1234, TcpState.Listen, 38701) },
                new[] { Udp(1234, 38700) },
                1234);

            Assert.AreEqual(0, result.Count);
        }

        [TestMethod]
        public void LeftoverConnections_AreNotConflicts()
        {
            // TIME_WAIT などで持ち主の無い行（PID 0）や、待ち受けでない TCP は数えない
            var result = PortChecker.FindConflicts(
                new[] { Tcp(0, TcpState.Other, 38701), Tcp(55, TcpState.Established, 38702) },
                new UdpEntry[0],
                null);

            Assert.AreEqual(0, result.Count);
        }
    }
}
