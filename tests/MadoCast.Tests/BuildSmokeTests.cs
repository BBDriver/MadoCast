using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests
{
    /// <summary>
    /// ビルド基盤の確認用。アプリのアセンブリを参照してテストが流れることだけを確かめる。
    /// 中身のテストはフェーズ 2-2 以降で足す。
    /// </summary>
    [TestClass]
    public class BuildSmokeTests
    {
        [TestMethod]
        public void AppAssembly_IsMadoCast_Version1()
        {
            var name = typeof(App).Assembly.GetName();

            Assert.AreEqual("MadoCast", name.Name);
            Assert.AreEqual(1, name.Version.Major);
        }
    }
}
