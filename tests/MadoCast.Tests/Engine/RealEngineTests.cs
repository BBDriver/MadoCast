using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MadoCast.Engine;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    /// <summary>
    /// 本物の uxplay.exe を EngineProcess で起動し、待ち受けまで進んだあと Ctrl+C で止まることを確かめる。
    /// 環境変数 MADOCAST_ENGINE_DIR に engine フォルダ（bin\uxplay.exe があるところ）を指定したときだけ動く。
    /// CI では build.yml が集めた engine を指定し、同梱物の欠けで起動できないことも検出する。
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class RealEngineTests
    {
        [TestMethod]
        [TestCategory("RealEngine")]
        [Timeout(120000)]
        public async Task Uxplay_StartsListening_AndStopsGracefullyWithCtrlC()
        {
            var engineDir = Environment.GetEnvironmentVariable("MADOCAST_ENGINE_DIR");
            if (string.IsNullOrEmpty(engineDir) || !File.Exists(Path.Combine(engineDir, "bin", "uxplay.exe")))
            {
                Assert.Inconclusive("MADOCAST_ENGINE_DIR が無いため、本物の uxplay.exe での確認を飛ばした");
            }

            var local = Path.Combine(Path.GetTempPath(), "MadoCast.Tests." + Guid.NewGuid().ToString("N"));
            var paths = new EnginePaths(Path.GetDirectoryName(Path.GetFullPath(engineDir).TrimEnd('\\')), local);
            Directory.CreateDirectory(paths.WorkDirectory);
            var rc = Path.Combine(local, "uxplayrc");
            File.WriteAllText(rc, "");

            var lines = new ConcurrentQueue<string>();
            try
            {
                using (var p = new EngineProcess())
                {
                    var listening = new TaskCompletionSource<bool>();
                    var exited = new TaskCompletionSource<EngineExitedEventArgs>();
                    p.OutputReceived += (s, e) =>
                    {
                        lines.Enqueue(e.Line);
                        if (e.Line.Contains("Initialized server socket")) listening.TrySetResult(true);
                    };
                    p.Exited += (s, e) => exited.TrySetResult(e);

                    var settings = new AppSettings { ReceiverName = "MadoCast-Test" };
                    var args = EngineArguments.Build(settings, VideoSink.D3D11, false, rc);
                    p.Start(paths.UxplayExe, args, paths.WorkDirectory,
                        paths.BuildEnvironment(Environment.GetEnvironmentVariable("SystemRoot")));

                    // 初回は GStreamer のプラグイン一覧を作るため 15 秒ほどかかる
                    await Task.WhenAny(listening.Task, exited.Task, Task.Delay(90000));
                    Assert.IsTrue(listening.Task.IsCompleted, "待ち受けまで進まなかった");

                    var result = await p.StopAsync(EngineProcess.DefaultStopTimeout);
                    var e2 = await exited.Task;

                    Assert.AreEqual(StopResult.Graceful, result);
                    Assert.AreEqual(0, e2.ExitCode);
                    Assert.IsTrue(e2.StopRequested);
                }
            }
            catch (Exception)
            {
                // 失敗の原因を追えるよう、uxplay.exe の出力をテスト結果に残す
                Console.WriteLine(string.Join(Environment.NewLine, lines.ToArray()));
                throw;
            }
            finally
            {
                try { Directory.Delete(local, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
