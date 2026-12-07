using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>前回の位置を戻す・画面の外なら主ディスプレイの中央（内部設計 6 章）。</summary>
    [TestClass]
    public class WindowPlacementTests
    {
        // 主ディスプレイ 1920x1080（下にタスクバー 48）と、その左にもう 1 枚
        private static readonly PixelRect Primary = new PixelRect(0, 0, 1920, 1032);
        private static readonly PixelRect Left = new PixelRect(-1920, 0, 0, 1032);
        private const int W = 540;
        private const int H = 720;

        [TestMethod]
        public void NoSavedPosition_CentersOnPrimary()
        {
            var p = WindowPlacement.Decide(null, W, H, new[] { Primary }, Primary);
            Assert.AreEqual((1920 - 540) / 2, p.Left);
            Assert.AreEqual((1032 - 720) / 2, p.Top);
        }

        [TestMethod]
        public void SavedOnSecondMonitor_IsKept()
        {
            var p = WindowPlacement.Decide(new WindowPosition(-1500, 200), W, H, new[] { Primary, Left }, Primary);
            Assert.AreEqual(-1500, p.Left);
            Assert.AreEqual(200, p.Top);
        }

        [TestMethod]
        public void SecondMonitorRemoved_CentersOnPrimary()
        {
            var p = WindowPlacement.Decide(new WindowPosition(-1500, 200), W, H, new[] { Primary }, Primary);
            Assert.AreEqual(690, p.Left);
        }

        [DataTestMethod]
        [DataRow(1900, 100, false)]   // 右端から 20 px しか出ていない
        [DataRow(1800, 100, true)]    // 120 px 出ていれば掴める
        [DataRow(100, 1025, false)]   // タイトルバーがタスクバーの裏
        [DataRow(100, 1000, true)]
        [DataRow(100, -20, false)]    // タイトルバーが上にはみ出している（下 12 px だけ）
        [DataRow(-400, 0, true)]      // 左にはみ出しても、見えている 140 px で掴める
        [DataRow(-500, 0, false)]     // 見えているのが 40 px だけ
        public void TitleBarMustBeVisible(int left, int top, bool expected)
        {
            Assert.AreEqual(expected, WindowPlacement.IsReachable(new WindowPosition(left, top), W, H, new[] { Primary }));
        }

        [TestMethod]
        public void NoMonitors_IsNotReachable()
        {
            Assert.IsFalse(WindowPlacement.IsReachable(new WindowPosition(0, 0), W, H, new PixelRect[0]));
        }
    }
}
