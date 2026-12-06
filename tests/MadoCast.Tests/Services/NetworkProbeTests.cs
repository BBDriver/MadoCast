using MadoCast.Engine;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>「開始」時のネットワーク確認（M-W01・M-W02）。D-01・D-02 も同じ判定を使う。</summary>
    [TestClass]
    public class NetworkProbeTests
    {
        private static NetworkSnapshot Snapshot(bool hasLan, params NetworkCategory[] categories)
        {
            var list = new NetworkInfo[categories.Length];
            for (var i = 0; i < categories.Length; i++) list[i] = new NetworkInfo("net" + i, categories[i]);
            return new NetworkSnapshot(hasLan, list);
        }

        [TestMethod]
        public void NoLan_IsDisconnected()
        {
            Assert.AreEqual(NetworkStatus.Disconnected, NetworkProbe.Evaluate(Snapshot(false, NetworkCategory.Private)));
        }

        [TestMethod]
        public void AllPrivateOrDomain_IsPrivate()
        {
            Assert.AreEqual(NetworkStatus.Private, NetworkProbe.Evaluate(Snapshot(true, NetworkCategory.Private, NetworkCategory.Domain)));
        }

        [TestMethod]
        public void AnyPublic_IsPublic()
        {
            Assert.AreEqual(NetworkStatus.Public, NetworkProbe.Evaluate(Snapshot(true, NetworkCategory.Private, NetworkCategory.Public)));
        }

        [TestMethod]
        public void CategoryUnreadable_DoesNotBlock()
        {
            Assert.AreEqual(NetworkStatus.Private, NetworkProbe.Evaluate(new NetworkSnapshot(true, null)));
        }

        [TestMethod]
        public void RealMachine_ReadsCategories()
        {
            // 値はこの PC の環境で変わるので、COM から読めることだけを確かめる
            var snapshot = new NetworkProbe().Read();

            Assert.IsNotNull(snapshot.Networks, "Network List Manager から読めなかった");
        }
    }
}
