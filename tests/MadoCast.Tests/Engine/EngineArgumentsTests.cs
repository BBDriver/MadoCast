using System;
using System.Collections.Generic;
using System.Linq;
using MadoCast.Engine;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class EngineArgumentsTests
    {
        private const string Rc = @"C:\Program Files\MadoCast\engine\uxplayrc";

        [TestMethod]
        public void Defaults_MatchDesignTable()
        {
            var args = EngineArguments.Build(new AppSettings(), VideoSink.D3D12, false, Rc);

            CollectionAssert.AreEqual(new[]
            {
                "-rc", Rc,
                "-n", "MadoCast", "-nh",
                "-fps", "60",
                "-s", "1920x1080@60",
                "-vs", "d3d12videosink",
                "-as", "wasapisink",
                "-p", "38700",
                "-vsync", "no",
            }, args);
        }

        [TestMethod]
        public void AllNonDefaults_MatchDesignTable()
        {
            var s = new AppSettings
            {
                ReceiverName = "Living Room-2",
                PinMode = PinMode.Fixed,
                FixedPin = "0420",
                FrameRate = 30,
                Resolution = VideoResolution.Hd720,
                UseH265 = true,
                AudioEnabled = false,
            };

            var args = EngineArguments.Build(s, VideoSink.D3D11, true, Rc);

            CollectionAssert.AreEqual(new[]
            {
                "-rc", Rc,
                "-n", "Living Room-2", "-nh",
                "-pin", "0420",
                "-fps", "30",
                "-s", "1280x720@30",
                "-h265",
                "-vs", "d3d11videosink",
                "-as", "0",
                "-mp4", "rec",
                "-p", "38700",
                "-vsync", "no",
            }, args);
        }

        [TestMethod]
        public void RandomPin_UsesSessionPin()
        {
            // 値なしの -pin では受信待ちの間に PIN を表示できないため、MadoCast が起動のたびに決めて渡す
            var s = new AppSettings { PinMode = PinMode.Random, FixedPin = "1234" };

            var args = EngineArguments.Build(s, VideoSink.D3D12, false, Rc, "0042");

            Assert.AreEqual("0042", ValueOf(args, "-pin"));
            Assert.AreEqual("0042", EngineArguments.DisplayPin(s, "0042"));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("0000")]
        [DataRow("12")]
        public void RandomPin_WithoutValidSessionPin_IsRejected(string sessionPin)
        {
            var s = new AppSettings { PinMode = PinMode.Random };

            Assert.ThrowsException<ArgumentException>(() => EngineArguments.Build(s, VideoSink.D3D12, false, Rc, sessionPin));
        }

        [TestMethod]
        public void NewSessionPin_IsAlways0001To9999()
        {
            var random = new Random(1);
            for (var i = 0; i < 20000; i++)
            {
                var pin = EngineArguments.NewSessionPin(random);
                Assert.AreEqual(4, pin.Length);
                var n = int.Parse(pin);
                Assert.IsTrue(n >= 1 && n <= 9999, pin);
            }
        }

        [TestMethod]
        public void DisplayPin_FollowsPinMode()
        {
            Assert.IsNull(EngineArguments.DisplayPin(new AppSettings { PinMode = PinMode.None }, "0042"));
            Assert.AreEqual("1234", EngineArguments.DisplayPin(new AppSettings { PinMode = PinMode.Fixed, FixedPin = "1234" }, "0042"));
        }

        /// <summary>
        /// 引数に関わる 7 項目（C-02/C-03、C-04、C-05、C-06、C-07、C-08、録画）の全組み合わせ 192 通りで、
        /// 各項目が対応表どおりの引数になり、ほかの項目に影響しないことを確かめる。
        /// C-01 は上のテストと受信名のテスト、C-09 は引数に出ない（録画は常に作業フォルダの rec）。
        /// </summary>
        [TestMethod]
        public void AllCombinations_EachSettingMapsIndependently()
        {
            var count = 0;
            foreach (var pin in new[] { PinMode.None, PinMode.Random, PinMode.Fixed })
            foreach (var fps in new[] { 60, 30 })
            foreach (var res in new[] { VideoResolution.FullHd1080, VideoResolution.Hd720 })
            foreach (var h265 in new[] { false, true })
            foreach (var sink in new[] { VideoSink.D3D12, VideoSink.D3D11 })
            foreach (var audio in new[] { true, false })
            foreach (var record in new[] { false, true })
            {
                var s = new AppSettings
                {
                    PinMode = pin,
                    FixedPin = "9999",
                    FrameRate = fps,
                    Resolution = res,
                    UseH265 = h265,
                    AudioEnabled = audio,
                };
                var args = EngineArguments.Build(s, sink, record, Rc, "0042");
                var label = string.Join(" ", args);

                Assert.AreEqual("-rc", args[0], label);
                Assert.AreEqual(Rc, args[1], label);
                Assert.AreEqual(ValueOf(args, "-n"), "MadoCast", label);
                Assert.IsTrue(args.Contains("-nh"), label);

                switch (pin)
                {
                    case PinMode.None:
                        Assert.IsFalse(args.Contains("-pin"), label);
                        break;
                    case PinMode.Random:
                        Assert.AreEqual("0042", ValueOf(args, "-pin"), label);
                        Assert.IsFalse(args.Contains("9999"), label);
                        break;
                    case PinMode.Fixed:
                        Assert.AreEqual("9999", ValueOf(args, "-pin"), label);
                        break;
                }

                Assert.AreEqual(fps.ToString(), ValueOf(args, "-fps"), label);
                var size = res == VideoResolution.FullHd1080 ? "1920x1080" : "1280x720";
                Assert.AreEqual(size + "@" + fps, ValueOf(args, "-s"), label);
                Assert.AreEqual(h265, args.Contains("-h265"), label);
                Assert.AreEqual(sink == VideoSink.D3D12 ? "d3d12videosink" : "d3d11videosink", ValueOf(args, "-vs"), label);
                Assert.AreEqual(audio ? "wasapisink" : "0", ValueOf(args, "-as"), label);
                if (record)
                {
                    Assert.AreEqual("rec", ValueOf(args, "-mp4"), label);
                }
                else
                {
                    Assert.IsFalse(args.Contains("-mp4"), label);
                }
                Assert.AreEqual("38700", ValueOf(args, "-p"), label);
                Assert.AreEqual("no", ValueOf(args, "-vsync"), label);

                // 値を持つ引数の値が「-」で始まらない（UxPlay が「値が無い」とみなすため）
                for (var i = 2; i < args.Length; i++)
                {
                    if (args[i - 1].StartsWith("-", StringComparison.Ordinal) && !IsFlag(args[i - 1]))
                    {
                        Assert.IsFalse(args[i].StartsWith("-", StringComparison.Ordinal), label);
                    }
                }
                count++;
            }
            Assert.AreEqual(192, count);
        }

        [TestMethod]
        public void RecordingFolderSetting_DoesNotChangeArguments()
        {
            var a = EngineArguments.Build(new AppSettings(), VideoSink.D3D12, true, Rc);
            var b = EngineArguments.Build(new AppSettings { RecordingFolder = @"D:\録画 フォルダ" }, VideoSink.D3D12, true, Rc);

            CollectionAssert.AreEqual(a, b);
        }

        [TestMethod]
        public void AutoSink_IsRejected()
        {
            Assert.ThrowsException<ArgumentException>(
                () => EngineArguments.Build(new AppSettings(), VideoSink.Auto, false, Rc));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("-MadoCast")]
        public void InvalidReceiverName_IsRejected(string name)
        {
            Assert.ThrowsException<ArgumentException>(
                () => EngineArguments.Build(new AppSettings { ReceiverName = name }, VideoSink.D3D12, false, Rc));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("123")]
        [DataRow("12345")]
        [DataRow("12a4")]
        [DataRow("0000")]
        [DataRow("-123")]
        public void InvalidFixedPin_IsRejected(string pin)
        {
            var s = new AppSettings { PinMode = PinMode.Fixed, FixedPin = pin };

            Assert.ThrowsException<ArgumentException>(() => EngineArguments.Build(s, VideoSink.D3D12, false, Rc));
        }

        [TestMethod]
        public void InvalidFixedPin_IsIgnoredWhenPinModeIsNotFixed()
        {
            var s = new AppSettings { PinMode = PinMode.None, FixedPin = "0000" };

            var args = EngineArguments.Build(s, VideoSink.D3D12, false, Rc);

            Assert.IsFalse(args.Contains("-pin"));
        }

        [DataTestMethod]
        [DataRow(0)]
        [DataRow(24)]
        [DataRow(120)]
        public void InvalidFrameRate_IsRejected(int fps)
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(
                () => EngineArguments.Build(new AppSettings { FrameRate = fps }, VideoSink.D3D12, false, Rc));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        public void MissingRcFile_IsRejected(string rc)
        {
            Assert.ThrowsException<ArgumentException>(
                () => EngineArguments.Build(new AppSettings(), VideoSink.D3D12, false, rc));
        }

        [TestMethod]
        public void NullSettings_IsRejected()
        {
            Assert.ThrowsException<ArgumentNullException>(
                () => EngineArguments.Build(null, VideoSink.D3D12, false, Rc));
        }

        private static string ValueOf(IList<string> args, string option)
        {
            var i = args.IndexOf(option);
            Assert.IsTrue(i >= 0 && i + 1 < args.Count, option + " がありません");
            return args[i + 1];
        }

        private static bool IsFlag(string option)
        {
            // 値を取らない引数
            return option == "-nh" || option == "-h265";
        }
    }
}
