using System;
using System.IO;
using System.Linq;
using MadoCast.Engine;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    [TestClass]
    public class RecordingManagerTests
    {
        private static readonly DateTime Start = new DateTime(2026, 12, 7, 21, 15, 30, DateTimeKind.Local);

        private string _root;
        private string _work;
        private string _save;

        [TestInitialize]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "MadoCast.Tests." + Guid.NewGuid().ToString("N"));
            _work = Path.Combine(_root, "engine-home");
            _save = Path.Combine(_root, "ビデオ 保存先", "MadoCast");
            Directory.CreateDirectory(_work);
        }

        [TestCleanup]
        public void TearDown()
        {
            foreach (var f in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(f, FileAttributes.Normal);
            }
            Directory.Delete(_root, true);
        }

        private string Rec(string name, string content = "mp4")
        {
            var path = Path.Combine(_work, name);
            File.WriteAllText(path, content);
            return path;
        }

        private RecordingManager Manager()
        {
            return new RecordingManager(_work, () => _save);
        }

        [TestMethod]
        public void SaveFinished_RenamesToConnectionStartAndMoves()
        {
            Rec("rec.1.H264.AAC.mp4", "video");

            var r = Manager().SaveFinished(Start);

            Assert.IsTrue(r.Succeeded);
            var saved = r.SavedFiles.Single();
            Assert.AreEqual(Path.Combine(_save, "MadoCast_20261207_211530.mp4"), saved);
            Assert.AreEqual("video", File.ReadAllText(saved));
            Assert.AreEqual(0, Directory.GetFiles(_work).Length, "作業フォルダには残らない");
        }

        [TestMethod]
        public void SaveFinished_CreatesSaveFolder()
        {
            Assert.IsFalse(Directory.Exists(_save));
            Rec("rec.1.H265.ALAC.mp4");

            Manager().SaveFinished(Start);

            Assert.IsTrue(Directory.Exists(_save));
        }

        [TestMethod]
        public void SaveFinished_NothingRecorded_SucceedsWithNoFiles()
        {
            var r = Manager().SaveFinished(Start);

            Assert.IsTrue(r.Succeeded);
            Assert.AreEqual(0, r.SavedFiles.Count);
            Assert.IsFalse(Directory.Exists(_save), "何も無ければ保存先も作らない");
        }

        [TestMethod]
        public void SameSecond_GetsSuffix()
        {
            Directory.CreateDirectory(_save);
            File.WriteAllText(Path.Combine(_save, "MadoCast_20261207_211530.mp4"), "old");
            Rec("rec.1.H264.AAC.mp4", "new");

            var saved = Manager().SaveFinished(Start).SavedFiles.Single();

            Assert.AreEqual("MadoCast_20261207_211530_2.mp4", Path.GetFileName(saved));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(_save, "MadoCast_20261207_211530.mp4")), "既存のファイルは上書きしない");
        }

        [TestMethod]
        public void FileStillBeingWritten_IsLeftForNextTime()
        {
            // 前の接続のファイルを移す間に、すぐ再接続して次のファイルを書いている
            Rec("rec.1.H264.AAC.mp4");
            var writing = Rec("rec.2.H264.AAC.mp4");

            RecordingSaveResult r;
            using (new FileStream(writing, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                r = Manager().SaveFinished(Start);
            }

            Assert.IsTrue(r.Succeeded);
            Assert.AreEqual(1, r.SavedFiles.Count);
            Assert.IsTrue(File.Exists(writing), "書き込み中のファイルは残す");

            var next = Manager().SaveFinished(Start.AddMinutes(5));
            Assert.AreEqual("MadoCast_20261207_212030.mp4", Path.GetFileName(next.SavedFiles.Single()));
        }

        [TestMethod]
        public void OlderLeftover_IsNamedByItsCreationTime_NewestByConnectionStart()
        {
            var old = Rec("rec.1.H264.AAC.mp4");
            File.SetCreationTime(old, new DateTime(2026, 12, 1, 8, 0, 0));
            Rec("rec.2.H264.AAC.mp4");

            var names = Manager().SaveFinished(Start).SavedFiles.Select(Path.GetFileName).ToArray();

            CollectionAssert.AreEqual(new[] { "MadoCast_20261201_080000.mp4", "MadoCast_20261207_211530.mp4" }, names);
        }

        [TestMethod]
        public void RescueLeftovers_UsesCreationTime()
        {
            var a = Rec("rec.1.H264.AAC.mp4");
            File.SetCreationTime(a, new DateTime(2026, 12, 6, 23, 59, 58));

            var r = Manager().RescueLeftovers();

            Assert.AreEqual("MadoCast_20261206_235958.mp4", Path.GetFileName(r.SavedFiles.Single()));
            Assert.AreEqual(0, Manager().FindRecordings().Count);
        }

        [TestMethod]
        public void FindRecordings_OrdersByNumber_AndIgnoresOtherFiles()
        {
            Rec("rec.10.H264.AAC.mp4");
            Rec("rec.2.H265.AAC.mp4");
            Rec("rec.1.H264.mp4");
            Rec("record.1.H264.AAC.mp4");
            Rec("rec.x.H264.AAC.mp4");
            Rec(".uxplay.register");
            Rec("rec.3.H264.AAC.mp4.part");

            var names = Manager().FindRecordings().Select(Path.GetFileName).ToArray();

            CollectionAssert.AreEqual(new[] { "rec.1.H264.mp4", "rec.2.H265.AAC.mp4", "rec.10.H264.AAC.mp4" }, names);
        }

        [TestMethod]
        public void UnwritableSaveFolder_FailsAndKeepsFile()
        {
            // 保存先の場所にファイルがあってフォルダを作れない
            Directory.CreateDirectory(Path.GetDirectoryName(_save));
            File.WriteAllText(_save, "not a folder");
            var rec = Rec("rec.1.H264.AAC.mp4");

            var r = Manager().SaveFinished(Start);

            Assert.IsFalse(r.Succeeded);
            Assert.IsNotNull(r.Error);
            CollectionAssert.AreEqual(new[] { rec }, r.FailedFiles.ToArray());
            Assert.IsTrue(File.Exists(rec), "保存できなかった録画は作業フォルダに残す（次の確定でもう一度試す）");
        }

        [TestMethod]
        public void SaveFolder_IsAskedEachTime()
        {
            var folder = Path.Combine(_root, "first");
            var m = new RecordingManager(_work, () => folder);
            Rec("rec.1.H264.AAC.mp4");
            m.SaveFinished(Start);

            folder = Path.Combine(_root, "second");
            Rec("rec.2.H264.AAC.mp4");
            m.SaveFinished(Start.AddMinutes(1));

            Assert.AreEqual(1, Directory.GetFiles(Path.Combine(_root, "first")).Length);
            Assert.AreEqual(1, Directory.GetFiles(Path.Combine(_root, "second")).Length);
        }

        [TestMethod]
        public void ResolveSaveFolder_DefaultsToVideosMadoCast()
        {
            var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "MadoCast");

            Assert.AreEqual(expected, RecordingManager.ResolveSaveFolder(""));
            Assert.AreEqual(expected, RecordingManager.ResolveSaveFolder(null));
            Assert.AreEqual(@"D:\録画", RecordingManager.ResolveSaveFolder(@"D:\録画"));
        }

        [TestMethod]
        public void FileNameFor_UsesLocalTime24h()
        {
            Assert.AreEqual("MadoCast_20260105_090807.mp4", RecordingManager.FileNameFor(new DateTime(2026, 1, 5, 9, 8, 7)));
            Assert.AreEqual("MadoCast_20261231_235959.mp4", RecordingManager.FileNameFor(new DateTime(2026, 12, 31, 23, 59, 59)));
        }
    }
}
