using System;
using System.IO;
using System.Linq;
using System.Text;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>settings.json の読み書き（内部設計 6 章）。</summary>
    [TestClass]
    public class SettingsStoreTests
    {
        private string _dir;
        private SettingsStore _store;

        [TestInitialize]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "MadoCastTests", Guid.NewGuid().ToString("N"));
            _store = new SettingsStore(Path.Combine(_dir, "MadoCast", "settings.json"));
        }

        [TestCleanup]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private void WriteFile(string json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_store.FilePath));
            File.WriteAllText(_store.FilePath, json, new UTF8Encoding(false));
        }

        private static void AssertDefaults(AppSettings s)
        {
            var d = new AppSettings();
            Assert.AreEqual(d.ReceiverName, s.ReceiverName);
            Assert.AreEqual(d.PinMode, s.PinMode);
            Assert.AreEqual(d.FixedPin, s.FixedPin);
            Assert.AreEqual(d.FrameRate, s.FrameRate);
            Assert.AreEqual(d.Resolution, s.Resolution);
            Assert.AreEqual(d.UseH265, s.UseH265);
            Assert.AreEqual(d.VideoSink, s.VideoSink);
            Assert.AreEqual(d.AudioEnabled, s.AudioEnabled);
            Assert.AreEqual(d.RecordingFolder, s.RecordingFolder);
        }

        [TestMethod]
        public void NoFile_DefaultsWithoutMessage()
        {
            var r = _store.Load();

            AssertDefaults(r.Settings);
            Assert.IsFalse(r.WasBroken, "初回の起動で M-E06 を出さない");
            Assert.IsNull(r.Window);
            Assert.AreEqual(0, r.ResetItems.Count);
        }

        [TestMethod]
        public void SaveThenLoad_RoundTripsEveryItem()
        {
            var s = new AppSettings
            {
                ReceiverName = "Living PC",
                PinMode = PinMode.Fixed,
                FixedPin = "0420",
                FrameRate = 30,
                Resolution = VideoResolution.Hd720,
                UseH265 = true,
                VideoSink = VideoSink.D3D11,
                AudioEnabled = false,
                RecordingFolder = _dir,
            };
            Directory.CreateDirectory(_dir);

            _store.Save(s, new WindowPosition(-1500, 240));
            var r = _store.Load();

            Assert.AreEqual("Living PC", r.Settings.ReceiverName);
            Assert.AreEqual(PinMode.Fixed, r.Settings.PinMode);
            Assert.AreEqual("0420", r.Settings.FixedPin);
            Assert.AreEqual(30, r.Settings.FrameRate);
            Assert.AreEqual(VideoResolution.Hd720, r.Settings.Resolution);
            Assert.IsTrue(r.Settings.UseH265);
            Assert.AreEqual(VideoSink.D3D11, r.Settings.VideoSink);
            Assert.IsFalse(r.Settings.AudioEnabled);
            Assert.AreEqual(_dir, r.Settings.RecordingFolder);
            Assert.AreEqual(-1500, r.Window.Value.Left, "左のモニターは負の座標");
            Assert.AreEqual(240, r.Window.Value.Top);
            Assert.IsFalse(r.WasBroken);
            Assert.AreEqual(0, r.ResetItems.Count);
        }

        [TestMethod]
        public void Save_WritesDesignFormat()
        {
            _store.Save(new AppSettings(), new WindowPosition(120, 120));

            var json = File.ReadAllText(_store.FilePath, Encoding.UTF8);
            StringAssert.Contains(json, "\"schemaVersion\": 1");
            StringAssert.Contains(json, "\"receiverName\": \"MadoCast\"");
            StringAssert.Contains(json, "\"pinMode\": \"None\"");
            StringAssert.Contains(json, "\"resolution\": \"1920x1080\"");
            StringAssert.Contains(json, "\"useH265\": false");
            StringAssert.Contains(json, "\"videoSink\": \"Auto\"");
            StringAssert.Contains(json, "\"recordingFolder\": \"\"");
            StringAssert.Contains(json, "\"left\": 120");
            var bytes = File.ReadAllBytes(_store.FilePath);
            Assert.AreNotEqual(0xEF, bytes[0], "BOM は付けない");
            Assert.IsFalse(File.Exists(_store.FilePath + ".tmp"), "一時ファイルは残さない");
        }

        [TestMethod]
        public void Save_OverwritesExistingFile()
        {
            _store.Save(new AppSettings { ReceiverName = "First" }, null);
            _store.Save(new AppSettings { ReceiverName = "Second" }, null);

            Assert.AreEqual("Second", _store.Load().Settings.ReceiverName);
            Assert.IsFalse(File.Exists(_store.FilePath + ".tmp"));
        }

        [DataTestMethod]
        [DataRow("")]
        [DataRow("{ \"receiverName\": ")]
        [DataRow("これは JSON ではない")]
        [DataRow("[1, 2, 3]")]
        [DataRow("\"MadoCast\"")]
        public void BrokenFile_BacksUpAndStartsWithDefaults(string content)
        {
            WriteFile(content);

            var r = _store.Load();

            Assert.IsTrue(r.WasBroken, "M-E06");
            AssertDefaults(r.Settings);
            Assert.IsTrue(File.Exists(_store.BackupPath), "settings.json.bak に退避する");
            Assert.AreEqual(content, File.ReadAllText(_store.BackupPath, Encoding.UTF8));
        }

        [TestMethod]
        public void WrongTypes_ResetOnlyThoseItems()
        {
            WriteFile(@"{
  ""schemaVersion"": 1,
  ""receiverName"": 123,
  ""pinMode"": ""Random"",
  ""fixedPin"": 4321,
  ""frameRate"": ""60"",
  ""resolution"": ""1280x720"",
  ""useH265"": ""true"",
  ""videoSink"": ""D3D12"",
  ""audioEnabled"": null,
  ""recordingFolder"": false,
  ""window"": [1, 2]
}");

            var r = _store.Load();

            Assert.IsFalse(r.WasBroken, "項目ごとの誤りでは M-E06 を出さない");
            Assert.AreEqual("MadoCast", r.Settings.ReceiverName);
            Assert.AreEqual(PinMode.Random, r.Settings.PinMode, "正しい項目は残す");
            Assert.AreEqual("1234", r.Settings.FixedPin);
            Assert.AreEqual(60, r.Settings.FrameRate);
            Assert.AreEqual(VideoResolution.Hd720, r.Settings.Resolution);
            Assert.IsFalse(r.Settings.UseH265);
            Assert.AreEqual(VideoSink.D3D12, r.Settings.VideoSink);
            Assert.IsTrue(r.Settings.AudioEnabled);
            Assert.AreEqual("", r.Settings.RecordingFolder);
            Assert.IsNull(r.Window);
            CollectionAssert.AreEquivalent(
                new[] { "receiverName", "fixedPin", "frameRate", "useH265", "audioEnabled", "recordingFolder", "window" },
                r.ResetItems.ToArray());
        }

        [TestMethod]
        public void ValuesAgainstRules_ResetOnlyThoseItems()
        {
            WriteFile(@"{
  ""receiverName"": ""-bad name!"",
  ""pinMode"": ""fixed"",
  ""fixedPin"": ""0000"",
  ""frameRate"": 120,
  ""resolution"": ""3840x2160"",
  ""videoSink"": ""1"",
  ""recordingFolder"": ""Z:\\no\\such\\folder"",
  ""window"": { ""left"": 1.5, ""top"": 10 }
}");

            var r = _store.Load();

            AssertDefaults(r.Settings);
            Assert.IsNull(r.Window);
            CollectionAssert.AreEquivalent(
                new[] { "receiverName", "pinMode", "fixedPin", "frameRate", "resolution", "videoSink", "recordingFolder", "window" },
                r.ResetItems.ToArray());
            Assert.IsFalse(File.Exists(_store.BackupPath), "項目ごとの誤りでは退避しない");
        }

        [TestMethod]
        public void UnknownAndMissingItems_AreIgnored()
        {
            // 新しい版で増えた項目を古い版が読む／古い版のファイルを新しい版が読む（N-12 の上書きインストール）
            WriteFile(@"{
  ""schemaVersion"": 2,
  ""receiverName"": ""Den"",
  ""futureOption"": { ""nested"": [1, 2] },
  ""another"": ""x""
}");

            var r = _store.Load();

            Assert.AreEqual("Den", r.Settings.ReceiverName);
            Assert.AreEqual(60, r.Settings.FrameRate, "無い項目は初期値");
            Assert.AreEqual(0, r.ResetItems.Count, "無い項目と知らない項目は「戻した」に数えない");
            Assert.IsFalse(r.WasBroken);
        }

        [TestMethod]
        public void FileWithBom_IsRead()
        {
            // メモ帳で直して保存した人など
            Directory.CreateDirectory(Path.GetDirectoryName(_store.FilePath));
            File.WriteAllText(_store.FilePath, "{ \"receiverName\": \"Notepad\" }", new UTF8Encoding(true));

            var r = _store.Load();

            Assert.IsFalse(r.WasBroken);
            Assert.AreEqual("Notepad", r.Settings.ReceiverName);
        }

        [TestMethod]
        public void UnicodeFolder_RoundTrips()
        {
            var folder = Path.Combine(_dir, "録画 フォルダ");
            Directory.CreateDirectory(folder);

            _store.Save(new AppSettings { RecordingFolder = folder }, null);

            Assert.AreEqual(folder, _store.Load().Settings.RecordingFolder);
        }
    }
}
