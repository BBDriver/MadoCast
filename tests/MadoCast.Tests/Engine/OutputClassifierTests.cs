using System;
using System.IO;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    /// <summary>
    /// リポジトリの engine\messages.json（テストの出力フォルダに複写される）を、製造前の検証で実際に出た行で確かめる。
    /// </summary>
    [TestClass]
    public class OutputClassifierTests
    {
        private static OutputClassifier _classifier;

        [ClassInitialize]
        public static void LoadRepositoryRules(TestContext context)
        {
            _classifier = OutputClassifier.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "messages.json"));
        }

        [DataTestMethod]
        // S5: 映像ウィンドウを × で閉じた。映像のエラーより先に当たること（d3d11 への切替えや M-E03 にしない）
        [DataRow("GStreamer error (video): d3d12videosink_h264 Output window was closed", "video-window-closed", OutputKind.Info)]
        // 存在しない出力方式を指定した（uxplay.exe は終了しない）
        [DataRow("*** ERROR: GStreamer gst_parse_launch failed to create video pipeline 1", "video-element-missing", OutputKind.VideoOutputFailed)]
        // 映像の出力中のエラー（形だけ。d3d12 が使えない PC の実際の文言は未観測）
        [DataRow("GStreamer error (video): d3d12videosink_h264 Failed to create device", "video-runtime-error", OutputKind.VideoOutputFailed)]
        // 録画先に書けない（終了コード 1 ですぐ終わる）
        [DataRow(@"Z:\nope\rec cannot be written to:", "mp4-not-writable", OutputKind.RecordingFailed)]
        [DataRow(@"Started recording to: rec.1.H264.AAC.mp4", "recording-started", OutputKind.Info)]
        [DataRow("Stopped recording", "recording-stopped", OutputKind.Info)]
        // 同梱のプラグインが足りない（CI で実際に出た）
        [DataRow("Required gstreamer plugin 'autodetect' not found", "plugin-missing", OutputKind.EngineFilesMissing)]
        public void ObservedLines_AreClassified(string line, string expectedId, OutputKind expectedKind)
        {
            var m = _classifier.Classify(line);

            Assert.AreEqual(expectedId, m.RuleId);
            Assert.AreEqual(expectedKind, m.Kind);
        }

        [DataTestMethod]
        [DataRow("UxPlay 1.74: An Open-Source AirPlay mirroring and audio-streaming server.")]
        [DataRow("Initialized server socket(s)")]
        [DataRow("AirPlay volume -1.9 dB (slider 94%): GStreamer volume 0.806")]
        [DataRow("")]
        [DataRow(null)]
        public void OrdinaryLines_AreNotClassified(string line)
        {
            var m = _classifier.Classify(line);

            Assert.AreEqual(OutputKind.None, m.Kind);
            Assert.AreEqual("", m.RuleId);
        }

        [TestMethod]
        public void Match_IsCaseSensitive()
        {
            Assert.AreEqual(OutputKind.None, _classifier.Classify("stopped recording").Kind);
        }

        [TestMethod]
        public void FirstMatchingRuleWins()
        {
            var c = OutputClassifier.FromJson(@"{""rules"":[
                {""id"":""a"",""match"":""window was closed"",""kind"":""info""},
                {""id"":""b"",""match"":""GStreamer error"",""kind"":""video-output-failed""}]}");

            Assert.AreEqual("a", c.Classify("GStreamer error: window was closed").RuleId);
            Assert.AreEqual("b", c.Classify("GStreamer error: other").RuleId);
        }

        [TestMethod]
        public void UnknownKindAndExtraFields_AreTolerated()
        {
            // 新しい版の JSON を古いアプリが読んでも壊れない
            var c = OutputClassifier.FromJson(@"{""schemaVersion"":2,""future"":true,""rules"":[
                {""id"":""x"",""match"":""foo"",""kind"":""something-new"",""meaning"":""..."",""severity"":3},
                {""id"":""empty"",""match"":"""",""kind"":""info""}]}");

            Assert.AreEqual(1, c.RuleCount, "match が空の規則は捨てる");
            Assert.AreEqual(OutputKind.Info, c.Classify("foo").Kind);
        }

        [DataTestMethod]
        [DataRow("not json")]
        [DataRow("{}")]
        [DataRow(@"{""rules"":null}")]
        public void BrokenJson_IsRejected(string json)
        {
            Assert.ThrowsException<InvalidDataException>(() => OutputClassifier.FromJson(json));
        }
    }
}
