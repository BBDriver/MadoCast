using System;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>隠し要素 F-18（外部設計 9 章、内部設計 8 章、N-13）。</summary>
    [TestClass]
    public class AwesomeEffectTests
    {
        private static TimeSpan Ms(double ms)
        {
            return TimeSpan.FromMilliseconds(ms);
        }

        private static bool Type(AwesomeKeys keys, string text, double startMs = 0, double stepMs = 100)
        {
            var toggled = false;
            var t = startMs;
            foreach (var ch in text)
            {
                toggled = keys.Feed(ch == '?' ? (char?)null : ch, Ms(t));
                t += stepMs;
            }
            return toggled;
        }

        // ---------------------------------------------------------------- キー判定

        [TestMethod]
        public void Awesome_Toggles()
        {
            Assert.IsTrue(Type(new AwesomeKeys(), "awesome"));
        }

        [TestMethod]
        public void UpperCase_AlsoCounts()
        {
            Assert.IsTrue(Type(new AwesomeKeys(), "AWESOME"));
            Assert.IsTrue(Type(new AwesomeKeys(), "aWeSoMe"));
        }

        [TestMethod]
        public void Partial_DoesNotToggle()
        {
            Assert.IsFalse(Type(new AwesomeKeys(), "awesom"));
        }

        [TestMethod]
        public void WrongKey_StartsOver()
        {
            var keys = new AwesomeKeys();
            Assert.IsFalse(Type(keys, "awexome"));
            Assert.IsFalse(Type(keys, "aw?esome"), "英字以外のキーでも最初から");
        }

        [TestMethod]
        public void WrongKeyThatIsA_CountsAsFirstLetter()
        {
            Assert.IsTrue(Type(new AwesomeKeys(), "aawesome"));
            Assert.IsTrue(Type(new AwesomeKeys(), "awesaawesome"));
        }

        [TestMethod]
        public void TwoSecondGap_StartsOver()
        {
            var keys = new AwesomeKeys();
            Type(keys, "awe", 0);
            Assert.IsFalse(Type(keys, "some", 200 + 2001), "2 秒あくと最初から");

            keys = new AwesomeKeys();
            Type(keys, "awe", 0);
            Assert.IsTrue(Type(keys, "some", 200 + 2000), "ちょうど 2 秒は続けて数える");
        }

        [TestMethod]
        public void TypingTwice_TogglesTwice()
        {
            var keys = new AwesomeKeys();
            Assert.IsTrue(Type(keys, "awesome"));
            Assert.IsTrue(Type(keys, "awesome", 1000), "もう一度で元に戻す（呼んだ側が切り替える）");
        }

        [TestMethod]
        public void Reset_DropsProgress()
        {
            var keys = new AwesomeKeys();
            Type(keys, "awes");
            keys.Reset();
            Assert.IsFalse(Type(keys, "ome", 500));
        }

        // ---------------------------------------------------------------- 光らせ方

        [TestMethod]
        public void Hue_GoesRoundOncePerSecond()
        {
            Assert.AreEqual(0, AwesomePalette.At(Ms(0)).Hue, 1e-9);
            Assert.AreEqual(180, AwesomePalette.At(Ms(500)).Hue, 1e-6);
            for (var t = 0; t < 1000; t += 37)
            {
                Assert.AreEqual(AwesomePalette.At(Ms(t)).Hue, AwesomePalette.At(Ms(t + 1000)).Hue, 1e-6, "1 秒で 1 周");
                Assert.AreEqual(AwesomePalette.At(Ms(t)).Caption == AwesomePalette.At(Ms(t + 2000)).Caption, true, "2 秒後は同じ色");
            }
        }

        [TestMethod]
        public void BrightnessSwitches_AtMostThreePerSecond()
        {
            // 1ms 刻みで 5 秒見て、どの 1 秒の区間でも明暗の切替えが 3 回以下（N-13）
            const int span = 5000;
            var switches = new bool[span + 1];
            var prev = AwesomePalette.At(Ms(0)).IsBright;
            for (var t = 1; t <= span; t++)
            {
                var now = AwesomePalette.At(Ms(t)).IsBright;
                switches[t] = now != prev;
                prev = now;
            }
            var max = 0;
            for (var start = 1; start + 999 <= span; start++)
            {
                var count = 0;
                for (var t = start; t < start + 1000; t++) if (switches[t]) count++;
                max = Math.Max(max, count);
            }
            Assert.IsTrue(max <= 3, "1 秒の最大の切替え回数 " + max);
            Assert.IsTrue(max >= 1, "明暗は切り替わる");
            Assert.IsTrue(AwesomePalette.BrightnessSwitchesPerSecond <= 3);
        }

        [TestMethod]
        public void Brightness_IsFullOrDim()
        {
            byte r, g, b;
            var bright = AwesomePalette.At(Ms(0));
            AwesomePalette.FromHsv(0, 0.9, 1.0, out r, out g, out b);
            Assert.IsTrue(bright.IsBright);
            Assert.AreEqual(AwesomePalette.ToColorRef(r, g, b), bright.Caption);

            var dim = AwesomePalette.At(Ms(400));  // 1/3 秒を過ぎたら暗い方
            Assert.IsFalse(dim.IsBright);
            AwesomePalette.FromHsv(144, 0.9, 0.45, out r, out g, out b);
            Assert.AreEqual(AwesomePalette.ToColorRef(r, g, b), dim.Caption);
        }

        [TestMethod]
        public void Hsv_KnownColors()
        {
            byte r, g, b;
            AwesomePalette.FromHsv(0, 1, 1, out r, out g, out b);
            Assert.AreEqual(0x0000FF, AwesomePalette.ToColorRef(r, g, b), "赤は COLORREF で 0x0000FF");
            AwesomePalette.FromHsv(120, 1, 1, out r, out g, out b);
            Assert.AreEqual(0x00FF00, AwesomePalette.ToColorRef(r, g, b));
            AwesomePalette.FromHsv(240, 1, 1, out r, out g, out b);
            Assert.AreEqual(0xFF0000, AwesomePalette.ToColorRef(r, g, b));
        }

        [TestMethod]
        public void TextColor_KeepsTitleReadable()
        {
            const int black = 0x000000;
            const int white = 0xFFFFFF;
            var yellow = AwesomePalette.At(Ms(167));  // 色相 60°、明るい方
            Assert.IsTrue(yellow.IsBright);
            Assert.AreEqual(black, yellow.Text, "明るい黄は黒");
            var blue = AwesomePalette.At(Ms(690));    // 色相 248°、明るい方
            Assert.IsTrue(blue.IsBright);
            Assert.AreEqual(white, blue.Text, "青は白");
            for (var t = 0; t < 2000; t += 13)
            {
                var c = AwesomePalette.At(Ms(t));
                if (!c.IsBright) Assert.AreEqual(white, c.Text, "暗い方は白");
            }
        }
    }
}
