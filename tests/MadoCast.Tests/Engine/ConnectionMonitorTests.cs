using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class ConnectionMonitorTests
    {
        private const int Pid = 1234;

        private sealed class FakeTables : INetTables
        {
            public volatile TcpEntry[] Tcp = new TcpEntry[0];
            public volatile bool Throw;
            public int Reads;

            public IReadOnlyList<TcpEntry> GetTcpEntries()
            {
                System.Threading.Interlocked.Increment(ref Reads);
                if (Throw) throw new InvalidOperationException("読めない");
                return Tcp;
            }

            public IReadOnlyList<UdpEntry> GetUdpEntries()
            {
                return new UdpEntry[0];
            }
        }

        [TestMethod]
        public void Poll_RaisesTrackerEventsInOrder()
        {
            var tables = new FakeTables();
            var now = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc);
            var events = new List<ConnectionEventKind>();
            using (var m = new ConnectionMonitor(tables, new ConnectionTracker(Pid), () => now))
            {
                m.Changed += (s, e) => events.Add(e.Kind);

                m.Poll();
                tables.Tcp = new[]
                {
                    new TcpEntry(Pid, TcpState.Listen, IPAddress.Any, 38701, IPAddress.Any, 0),
                    new TcpEntry(Pid, TcpState.Established, IPAddress.Any, 38701, IPAddress.Parse("192.168.0.5"), 50000),
                };
                m.Poll();
                tables.Tcp = new[] { new TcpEntry(Pid, TcpState.Listen, IPAddress.Any, 38701, IPAddress.Any, 0) };
                now = now.AddSeconds(2);
                m.Poll();
            }

            CollectionAssert.AreEqual(new[]
            {
                ConnectionEventKind.ListeningStarted, ConnectionEventKind.Connected, ConnectionEventKind.Disconnected,
            }, events);
        }

        [TestMethod]
        public void ReadFailure_IsReportedAndMonitoringContinues()
        {
            var tables = new FakeTables { Throw = true };
            var failures = 0;
            var events = new List<ConnectionEventKind>();
            using (var m = new ConnectionMonitor(tables, Pid))
            {
                m.Failed += (s, e) => failures++;
                m.Changed += (s, e) => events.Add(e.Kind);

                m.Poll();
                tables.Throw = false;
                tables.Tcp = new[] { new TcpEntry(Pid, TcpState.Listen, IPAddress.Any, 38700, IPAddress.Any, 0) };
                m.Poll();
            }

            Assert.AreEqual(1, failures);
            CollectionAssert.AreEqual(new[] { ConnectionEventKind.ListeningStarted }, events);
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task Start_PollsUntilDisposed()
        {
            var tables = new FakeTables();
            var listening = new TaskCompletionSource<bool>();
            var m = new ConnectionMonitor(tables, Pid);
            m.Changed += (s, e) => listening.TrySetResult(true);
            m.Start();

            // 待ち受け前は 200ms ごとに読む
            await Task.Delay(700);
            Assert.IsTrue(tables.Reads >= 3, "読んだ回数: " + tables.Reads);

            tables.Tcp = new[] { new TcpEntry(Pid, TcpState.Listen, IPAddress.Any, 38701, IPAddress.Any, 0) };
            await Task.WhenAny(listening.Task, Task.Delay(3000));
            Assert.IsTrue(listening.Task.IsCompleted);

            m.Dispose();
            var readsAtDispose = tables.Reads;
            await Task.Delay(1200);
            Assert.IsTrue(tables.Reads <= readsAtDispose + 1, "止めたあとは読まない");
        }
    }
}
