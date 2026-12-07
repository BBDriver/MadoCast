using System;
using System.IO;
using System.Linq;
using System.Text;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>ログ（内部設計 6 章）。</summary>
    [TestClass]
    public class AppLogTests
    {
        private static readonly DateTime Started = new DateTime(2026, 12, 7, 21, 15, 30, 123);
        private string _dir;

        [TestInitialize]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "MadoCastTests", Guid.NewGuid().ToString("N"), "logs");
        }

        [TestCleanup]
        public void TearDown()
        {
            var parent = Path.GetDirectoryName(_dir);
            if (Directory.Exists(parent)) Directory.Delete(parent, true);
        }

        private static string[] ReadLines(string path)
        {
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                return r.ReadToEnd().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        [TestMethod]
        public void FileName_IsStartTime()
        {
            using (var log = new AppLog(_dir, () => Started))
            {
                Assert.AreEqual(Path.Combine(_dir, "MadoCast_20261207_211530.log"), log.FilePath);
            }
        }

        [TestMethod]
        public void Line_UsesDesignFormat()
        {
            using (var log = new AppLog(_dir, () => Started))
            {
                log.Write(LogLevel.Info, "Engine", "受信待ちになりました");
                log.Write(LogLevel.Warn, "Monitor", "x");
                log.Write(LogLevel.Error, "Receiver", "y");

                CollectionAssert.AreEqual(new[]
                {
                    "2026-12-07 21:15:30.123 [INFO ] [Engine] 受信待ちになりました",
                    "2026-12-07 21:15:30.123 [WARN ] [Monitor] x",
                    "2026-12-07 21:15:30.123 [ERROR] [Receiver] y",
                }, ReadLines(log.FilePath));
            }
            var bytes = File.ReadAllBytes(Path.Combine(_dir, "MadoCast_20261207_211530.log"));
            Assert.AreNotEqual(0xEF, bytes[0], "UTF-8（BOM なし）");
        }

        [TestMethod]
        public void MultiLineText_StaysOneLine()
        {
            var line = AppLog.FormatLine(Started, LogLevel.Error, "Receiver", "予期しない例外: A\r\n   at B\n   at C");
            Assert.AreEqual("2026-12-07 21:15:30.123 [ERROR] [Receiver] 予期しない例外: A |    at B    at C", line);
        }

        [DataTestMethod]
        [DataRow("Receiver", "状態: Stopped → Starting", LogLevel.Info)]
        [DataRow("uxplay", "エラー が出ても uxplay の行はそのまま", LogLevel.Info)]
        [DataRow("Receiver", "エラー E04: code=1", LogLevel.Error)]
        [DataRow("Engine", "異常終了 コード=-1", LogLevel.Error)]
        [DataRow("Receiver", "予期しない例外: System.Exception", LogLevel.Error)]
        [DataRow("Monitor", "接続表を読めなかった: x", LogLevel.Warn)]
        [DataRow("UI", "フォルダを開けなかった: x", LogLevel.Warn)]
        [DataRow("Receiver", "d3d12 が使えないため d3d11 で起動する", LogLevel.Warn)]
        [DataRow("Receiver", "15 秒たっても待ち受けない", LogLevel.Warn)]
        [DataRow("Receiver", "ネットワーク未接続のため開始しない（M-W02）", LogLevel.Info)]
        public void LevelFor_ReadsFailureWords(string category, string text, LogLevel expected)
        {
            Assert.AreEqual(expected, AppLog.LevelFor(category, text));
        }

        [TestMethod]
        public void Prune_KeepsNewestTenIncludingNewFile()
        {
            Directory.CreateDirectory(_dir);
            for (var i = 0; i < 12; i++)
            {
                File.WriteAllText(Path.Combine(_dir, AppLog.FileNameFor(Started.AddDays(-20 + i))), "old");
            }
            File.WriteAllText(Path.Combine(_dir, "other.txt"), "keep");

            using (var log = new AppLog(_dir, () => Started))
            {
                log.Write("App", "起動");
            }

            var files = Directory.GetFiles(_dir, "MadoCast_*.log").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList();
            Assert.AreEqual(10, files.Count);
            Assert.AreEqual(AppLog.FileNameFor(Started.AddDays(-20 + 3)), files[0], "古い 3 個が消える");
            Assert.AreEqual("MadoCast_20261207_211530.log", files[9]);
            Assert.IsTrue(File.Exists(Path.Combine(_dir, "other.txt")), "MadoCast のログ以外は触らない");
        }

        [TestMethod]
        public void Limit_DropsTheRestAndLeavesOneLine()
        {
            using (var log = new AppLog(_dir, () => Started, maxBytes: 400))
            {
                for (var i = 0; i < 50; i++) log.Write(LogLevel.Info, "uxplay", "line " + i);

                var lines = ReadLines(log.FilePath);
                Assert.AreEqual("2026-12-07 21:15:30.123 [WARN ] [Log] ログ上限に達しました", lines.Last());
                Assert.AreEqual(1, lines.Count(l => l.Contains(AppLog.LimitReachedText)));
                Assert.IsTrue(new FileInfo(log.FilePath).Length <= 400);
                Assert.IsTrue(lines.Length > 2, "上限までは書く");
            }
        }

        [TestMethod]
        public void UnwritableDirectory_DoesNotThrow()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_dir));
            File.WriteAllText(_dir, "ファイルがあってフォルダを作れない");

            using (var log = new AppLog(_dir, () => Started))
            {
                Assert.IsNull(log.FilePath);
                log.Write("App", "書けなくても止まらない");
            }
        }

        [TestMethod]
        public void Header_HasEverythingAndHidesFixedPin()
        {
            var s = new AppSettings { PinMode = PinMode.Fixed, FixedPin = "4821", ReceiverName = "Den" };

            var lines = AppLog.HeaderLines("1.0.0", "dcbeb07", 26300, new[] { "NVIDIA GeForce RTX 4070" }, s).ToList();

            CollectionAssert.AreEqual(new[]
            {
                "MadoCast 1.0.0",
                "UxPlay dcbeb07",
                "Windows 11 ビルド 26300",
                "GPU NVIDIA GeForce RTX 4070",
                "設定 receiverName=Den pinMode=Fixed fixedPin=**** frameRate=60 resolution=1920x1080 useH265=false videoSink=Auto audioEnabled=true recordingFolder=（初期値）",
            }, lines);
            Assert.IsFalse(string.Join("\n", lines).Contains("4821"), "固定 PIN を書かない");
        }

        [TestMethod]
        public void Header_UnknownParts()
        {
            var lines = AppLog.HeaderLines("1.0.0", null, 26300, new string[0], new AppSettings()).ToList();
            Assert.AreEqual("UxPlay （不明）", lines[1]);
            Assert.AreEqual("GPU （不明）", lines[3]);
        }
    }
}
