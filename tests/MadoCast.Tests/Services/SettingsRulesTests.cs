using System;
using System.IO;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>設定の入力チェック（外部設計 6 章の「入力チェック」列）。</summary>
    [TestClass]
    public class SettingsRulesTests
    {
        [DataTestMethod]
        [DataRow("MadoCast")]
        [DataRow("A")]
        [DataRow("Living PC")]
        [DataRow("Mado-Cast 2")]
        [DataRow("ABCDEFGHIJKLMNOPQRSTUVWX")]  // 24 文字
        public void ReceiverName_Valid(string name)
        {
            Assert.IsNull(SettingsRules.ReceiverNameError(name));
        }

        [DataTestMethod]
        [DataRow("", "受信名を入力してください。")]
        [DataRow("   ", "受信名を入力してください。")]
        [DataRow(null, "受信名を入力してください。")]
        [DataRow("ABCDEFGHIJKLMNOPQRSTUVWXY", "受信名は 24 文字以内にしてください。")]  // 25 文字
        [DataRow("まどキャスト", "受信名に使えるのは半角の英数字・スペース・ハイフンだけです。")]
        [DataRow("Mado_Cast", "受信名に使えるのは半角の英数字・スペース・ハイフンだけです。")]
        [DataRow("Ｍａｄｏ", "受信名に使えるのは半角の英数字・スペース・ハイフンだけです。")]
        [DataRow("Mado\"Cast", "受信名に使えるのは半角の英数字・スペース・ハイフンだけです。")]
        [DataRow("-MadoCast", "受信名の先頭にハイフンは使えません。")]
        public void ReceiverName_Invalid(string name, string expected)
        {
            Assert.AreEqual(expected, SettingsRules.ReceiverNameError(name));
        }

        [DataTestMethod]
        [DataRow("0001")]
        [DataRow("1234")]
        [DataRow("9999")]
        public void FixedPin_Valid(string pin)
        {
            Assert.IsNull(SettingsRules.FixedPinError(PinMode.Fixed, pin));
        }

        [DataTestMethod]
        [DataRow("0000")]
        [DataRow("123")]
        [DataRow("12345")]
        [DataRow("12a4")]
        [DataRow("１２３４")]
        [DataRow("")]
        [DataRow(null)]
        public void FixedPin_Invalid(string pin)
        {
            Assert.AreEqual("0001〜9999 の数字 4 桁にしてください。", SettingsRules.FixedPinError(PinMode.Fixed, pin));
        }

        [TestMethod]
        public void FixedPin_IgnoredUnlessFixed()
        {
            Assert.IsNull(SettingsRules.FixedPinError(PinMode.None, "0000"));
            Assert.IsNull(SettingsRules.FixedPinError(PinMode.Random, ""));
        }

        [TestMethod]
        public void RecordingFolder_EmptyIsDefault()
        {
            Assert.IsNull(SettingsRules.RecordingFolderError("", _ => false));
            Assert.IsNull(SettingsRules.RecordingFolderError(null, _ => false));
        }

        [TestMethod]
        public void RecordingFolder_MissingOrRelative()
        {
            Assert.AreEqual("フォルダが見つかりません。別のフォルダを選んでください。",
                SettingsRules.RecordingFolderError(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), _ => true));
            Assert.AreEqual("フォルダが見つかりません。別のフォルダを選んでください。",
                SettingsRules.RecordingFolderError("rec", _ => true));
        }

        [TestMethod]
        public void RecordingFolder_NotWritable()
        {
            Assert.AreEqual("このフォルダには保存できません。別のフォルダを選んでください。",
                SettingsRules.RecordingFolderError(Path.GetTempPath(), _ => false));
            Assert.IsNull(SettingsRules.RecordingFolderError(Path.GetTempPath(), _ => true));
        }

        [TestMethod]
        public void CanWriteFolder_RealFolders()
        {
            var dir = Path.Combine(Path.GetTempPath(), "MadoCast.Tests.Write." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Assert.IsTrue(SettingsRules.CanWriteFolder(dir));
                Assert.AreEqual(0, Directory.GetFiles(dir).Length, "確かめたファイルは残さない");
                Assert.IsFalse(SettingsRules.CanWriteFolder(Path.Combine(dir, "missing")));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
