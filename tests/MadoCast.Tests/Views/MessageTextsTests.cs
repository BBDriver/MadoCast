using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MadoCast.Engine;
using MadoCast.Views;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Views
{
    /// <summary>外部設計 8 章のメッセージ 14 件。</summary>
    [TestClass]
    public class MessageTextsTests
    {
        [TestMethod]
        public void EveryReceiverMessageHasText()
        {
            foreach (ReceiverMessageId id in Enum.GetValues(typeof(ReceiverMessageId)))
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(MessageTexts.For(id)), id.ToString());
            }
        }

        [TestMethod]
        public void All14MessagesAreDefined()
        {
            // 本文の定数（「。」「？」で終わるもの。ボタン名を除く）と M-I01 の関数で 14 件
            var ids = typeof(MessageTexts).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && Regex.IsMatch(f.Name, @"^[EWI]\d\d"))
                .Where(f =>
                {
                    var s = (string)f.GetValue(null);
                    return s.EndsWith("。") || s.EndsWith("？");
                })
                .Select(f => f.Name.Substring(0, 3))
                .Concat(new[] { "I01" })
                .Distinct()
                .ToList();

            CollectionAssert.AreEquivalent(
                new[] { "E01", "E02", "E03", "E04", "E05", "E06", "W01", "W02", "W03", "W04", "W05", "I01", "I02", "I03" },
                ids);
        }

        [TestMethod]
        public void I01_ShowsFileNameOnly()
        {
            var text = MessageTexts.For(new ReceiverMessage(ReceiverMessageId.RecordingSaved, @"C:\Users\a\Videos\MadoCast\MadoCast_20261207_211530.mp4"));

            Assert.AreEqual("録画を保存しました（MadoCast_20261207_211530.mp4）。", text);
        }

        [TestMethod]
        public void MessagesDoNotShowCodesOrInternals()
        {
            foreach (ReceiverMessageId id in Enum.GetValues(typeof(ReceiverMessageId)))
            {
                StringAssert.DoesNotMatch(MessageTexts.For(id), new Regex(@"M-[EWI]\d|uxplay|GStreamer|0x"), id.ToString());
            }
        }
    }
}
