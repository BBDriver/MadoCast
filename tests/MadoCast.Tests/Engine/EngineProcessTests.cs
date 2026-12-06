using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    /// <summary>
    /// 実際に子プロセスを起動する結合テスト。uxplay.exe の代わりに Windows 標準のコマンドを使う。
    /// Ctrl+C で止まる子 = ping、Ctrl+C を無視する子 = PowerShell（SetConsoleCtrlHandler で無視させる）。
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class EngineProcessTests
    {
        private static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        private static readonly string Ping = Path.Combine(System32, "PING.EXE");
        private static readonly string Cmd = Path.Combine(System32, "cmd.exe");
        private static readonly string PowerShell = Path.Combine(System32, @"WindowsPowerShell\v1.0\powershell.exe");

        [TestMethod]
        [Timeout(30000)]
        public async Task Stop_WithCtrlC_IsGraceful()
        {
            using (var p = new EngineProcess())
            {
                var lines = new ConcurrentQueue<string>();
                var exited = new TaskCompletionSource<EngineExitedEventArgs>();
                p.OutputReceived += (s, e) => lines.Enqueue(e.Line);
                p.Exited += (s, e) => exited.TrySetResult(e);

                p.Start(Ping, new[] { "-n", "30", "127.0.0.1" }, System32, null);
                Assert.IsTrue(p.ProcessId > 0);
                await WaitUntil(() => lines.Count >= 2, TimeSpan.FromSeconds(10));

                var result = await p.StopAsync(TimeSpan.FromSeconds(5));

                Assert.AreEqual(StopResult.Graceful, result);
                var e2 = await exited.Task;
                Assert.IsTrue(e2.StopRequested, "MadoCast が止めた終了として通知される");
                Assert.IsTrue(p.HasExited);
            }
        }

        /// <summary>
        /// 「Ctrl+C を無視する」設定は子プロセスに引き継がれる。止めたあと元に戻していないと、
        /// 次に起動した uxplay.exe が Ctrl+C で止まらなくなる。2 回続けて Ctrl+C で止まることを確かめる。
        /// </summary>
        [TestMethod]
        [Timeout(60000)]
        public async Task Stop_Twice_SecondChildStillRespondsToCtrlC()
        {
            for (var i = 0; i < 2; i++)
            {
                using (var p = new EngineProcess())
                {
                    var lines = 0;
                    p.OutputReceived += (s, e) => Interlocked.Increment(ref lines);
                    p.Start(Ping, new[] { "-n", "30", "127.0.0.1" }, System32, null);
                    await WaitUntil(() => Volatile.Read(ref lines) >= 2, TimeSpan.FromSeconds(10));

                    Assert.AreEqual(StopResult.Graceful, await p.StopAsync(TimeSpan.FromSeconds(5)), "回目: " + (i + 1));
                }
            }
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task Stop_WhenCtrlCIsIgnored_IsKilledAfterTimeout()
        {
            using (var p = new EngineProcess())
            {
                var ready = new TaskCompletionSource<bool>();
                p.OutputReceived += (s, e) => { if (e.Line.Contains("ready")) ready.TrySetResult(true); };

                // 子のほうで SetConsoleCtrlHandler(null, true) を呼び、Ctrl+C を無視させる
                const string script =
                    "Add-Type -Name K -Namespace W -MemberDefinition '[DllImport(\"kernel32.dll\")] public static extern bool SetConsoleCtrlHandler(System.IntPtr h, bool a);';" +
                    "[void][W.K]::SetConsoleCtrlHandler([IntPtr]::Zero, $true); 'ready'; Start-Sleep -Seconds 30";
                p.Start(PowerShell, new[] { "-NoProfile", "-Command", script }, System32, null);
                await Task.WhenAny(ready.Task, Task.Delay(20000));
                Assert.IsTrue(ready.Task.IsCompleted, "PowerShell が起動しない");

                var started = DateTime.UtcNow;
                var result = await p.StopAsync(TimeSpan.FromSeconds(1));

                Assert.AreEqual(StopResult.Killed, result);
                Assert.IsTrue(p.HasExited);
                Assert.IsTrue(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
            }
        }

        [TestMethod]
        [Timeout(30000)]
        public async Task UnexpectedExit_IsReportedWithExitCode()
        {
            using (var p = new EngineProcess())
            {
                var exited = new TaskCompletionSource<EngineExitedEventArgs>();
                p.Exited += (s, e) => exited.TrySetResult(e);

                p.Start(Cmd, new[] { "/c", "exit 3" }, System32, null);
                var e2 = await exited.Task;

                Assert.AreEqual(3, e2.ExitCode);
                Assert.IsFalse(e2.StopRequested, "MadoCast が止めていない終了は異常終了として扱う");
                Assert.AreEqual(StopResult.AlreadyExited, await p.StopAsync(TimeSpan.FromSeconds(1)));
            }
        }

        [TestMethod]
        [Timeout(30000)]
        public async Task OutputBeforeExit_IsAllDeliveredBeforeExited()
        {
            using (var p = new EngineProcess())
            {
                var lines = new ConcurrentQueue<EngineOutputEventArgs>();
                var exited = new TaskCompletionSource<int>();
                p.OutputReceived += (s, e) => lines.Enqueue(e);
                p.Exited += (s, e) => exited.TrySetResult(lines.Count);

                p.Start(Cmd, new[] { "/c", "echo out1& echo out2& echo err1 1>&2& exit 1" }, System32, null);
                var countAtExit = await exited.Task;

                Assert.AreEqual(3, countAtExit, "終了の通知より前に、出力はすべて届いている");
                CollectionAssert.AreEquivalent(new[] { "out1", "out2", "err1" }, lines.Select(l => l.Line.Trim()).ToArray());
                Assert.IsTrue(lines.Single(l => l.Line.Trim() == "err1").IsError);
            }
        }

        [TestMethod]
        [Timeout(30000)]
        public async Task EnvironmentAndWorkingDirectory_ArePassed()
        {
            var work = Path.Combine(Path.GetTempPath(), "MadoCast.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                using (var p = new EngineProcess())
                {
                    var lines = new ConcurrentQueue<string>();
                    var exited = new TaskCompletionSource<bool>();
                    p.OutputReceived += (s, e) => lines.Enqueue(e.Line.Trim());
                    p.Exited += (s, e) => exited.TrySetResult(true);

                    p.Start(Cmd, new[] { "/c", "echo HOME=%HOME%& cd" }, work,
                        new Dictionary<string, string> { ["HOME"] = @"X:\home with space" });
                    await exited.Task;

                    CollectionAssert.Contains(lines.ToArray(), @"HOME=X:\home with space");
                    CollectionAssert.Contains(lines.ToArray(), work);
                }
            }
            finally
            {
                Directory.Delete(work, true);
            }
        }

        [TestMethod]
        public void Start_Twice_IsRejected()
        {
            using (var p = new EngineProcess())
            {
                p.Start(Cmd, new[] { "/c", "exit 0" }, System32, null);
                Assert.ThrowsException<InvalidOperationException>(() => p.Start(Cmd, new[] { "/c", "exit 0" }, System32, null));
            }
        }

        private static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
        {
            var until = DateTime.UtcNow + timeout;
            while (!condition())
            {
                if (DateTime.UtcNow > until) Assert.Fail("時間内に条件を満たさなかった");
                await Task.Delay(50);
            }
        }
    }
}
