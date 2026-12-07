using System;
using System.Threading;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>多重起動の防止（内部設計 6 章、M-W04）。名前はテストごとに変え、本物の MadoCast とぶつけない。</summary>
    [TestClass]
    public class SingleInstanceTests
    {
        private string _mutex;
        private string _event;

        [TestInitialize]
        public void SetUp()
        {
            var id = Guid.NewGuid().ToString("N");
            _mutex = @"Local\MadoCastTest.Single." + id;
            _event = @"Local\MadoCastTest.Activate." + id;
        }

        /// <summary>Mutex はスレッドが持つので、2 つ目は別スレッド（別プロセスの代わり）で作る。</summary>
        private T OnOtherThread<T>(Func<T> f)
        {
            var result = default(T);
            var t = new Thread(() => result = f());
            t.Start();
            t.Join();
            return result;
        }

        [TestMethod]
        public void FirstIsFirst_SecondIsNot()
        {
            using (var first = new SingleInstance(_mutex, _event))
            {
                Assert.IsTrue(first.IsFirst);
                var secondIsFirst = OnOtherThread(() =>
                {
                    using (var second = new SingleInstance(_mutex, _event)) return second.IsFirst;
                });
                Assert.IsFalse(secondIsFirst);
            }
        }

        [TestMethod]
        public void SecondSignals_FirstIsActivated()
        {
            using (var first = new SingleInstance(_mutex, _event))
            using (var activated = new ManualResetEventSlim())
            {
                first.Listen(() => activated.Set());

                OnOtherThread(() =>
                {
                    using (var second = new SingleInstance(_mutex, _event))
                    {
                        second.SignalFirst();
                    }
                    return 0;
                });

                Assert.IsTrue(activated.Wait(TimeSpan.FromSeconds(5)), "1 つ目に知らせが届く");
            }
        }

        [TestMethod]
        public void SignalTwice_ActivatesTwice()
        {
            using (var first = new SingleInstance(_mutex, _event))
            {
                var count = 0;
                using (var twice = new CountdownEvent(2))
                {
                    first.Listen(() =>
                    {
                        Interlocked.Increment(ref count);
                        twice.Signal();
                    });
                    OnOtherThread(() =>
                    {
                        using (var second = new SingleInstance(_mutex, _event))
                        {
                            second.SignalFirst();
                            Thread.Sleep(200);
                            second.SignalFirst();
                        }
                        return 0;
                    });
                    Assert.IsTrue(twice.Wait(TimeSpan.FromSeconds(5)));
                }
                Assert.AreEqual(2, count);
            }
        }

        [TestMethod]
        public void AfterFirstExits_NextIsFirst()
        {
            new SingleInstance(_mutex, _event).Dispose();

            using (var again = new SingleInstance(_mutex, _event))
            {
                Assert.IsTrue(again.IsFirst, "終了したら次の起動が 1 つ目になる");
            }
        }

        [TestMethod]
        public void SecondCannotListen()
        {
            using (var first = new SingleInstance(_mutex, _event))
            {
                var threw = OnOtherThread(() =>
                {
                    using (var second = new SingleInstance(_mutex, _event))
                    {
                        try
                        {
                            second.Listen(() => { });
                            return false;
                        }
                        catch (InvalidOperationException)
                        {
                            return true;
                        }
                    }
                });
                Assert.IsTrue(threw);
            }
        }
    }
}
