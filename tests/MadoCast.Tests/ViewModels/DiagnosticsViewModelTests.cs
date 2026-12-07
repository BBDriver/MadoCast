using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MadoCast.Services.Diagnostics;
using MadoCast.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.ViewModels
{
    /// <summary>S-03 接続診断画面と DiagnosticsRunner（内部設計 7 章）。</summary>
    [TestClass]
    public class DiagnosticsViewModelTests
    {
        private sealed class FakeCheck : IDiagnosticCheck
        {
            private readonly Func<DiagnosticsContext, Task<CheckResult>> _run;

            public FakeCheck(string id, string name, Func<DiagnosticsContext, Task<CheckResult>> run, string action = null)
            {
                Id = id;
                Name = name;
                _run = run;
                ActionText = action;
            }

            public string Id { get; }
            public string Name { get; }
            public string ActionText { get; }

            public Task<CheckResult> RunAsync(DiagnosticsContext context)
            {
                return _run(context);
            }

            public static FakeCheck Returns(string id, CheckResult result, string action = null)
            {
                return new FakeCheck(id, "項目 " + id, c => Task.FromResult(result), action);
            }
        }

        private static readonly DateTime Now = new DateTime(2026, 12, 7, 21, 15, 30);

        private static DiagnosticsViewModel Vm(params IDiagnosticCheck[] checks)
        {
            var runner = new DiagnosticsRunner(checks, TimeSpan.FromMilliseconds(300));
            return new DiagnosticsViewModel(runner, () => new DiagnosticsContext { ReceiverName = "MadoCast" }, () => Now,
                                            "1.0.0", 26100, @"C:\Users\a\AppData\Local\MadoCast\logs");
        }

        [TestMethod]
        public void Run_FillsEveryRowInOrder()
        {
            var order = new List<string>();
            var vm = Vm(
                new FakeCheck("D-01", "ネットワーク接続", c => { order.Add("D-01"); return Task.FromResult(CheckResult.Ok()); }),
                new FakeCheck("D-02", "ネットワークの種類", c => { order.Add("D-02"); return Task.FromResult(CheckResult.Ng("対処", "パブリック（home）")); }));

            vm.RunAsync().Wait();

            CollectionAssert.AreEqual(new[] { "D-01", "D-02" }, order);
            Assert.AreEqual("OK", vm.Rows[0].StatusText);
            Assert.AreEqual(CheckRowState.Ng, vm.Rows[1].State);
            Assert.AreEqual("パブリック（home）", vm.Rows[1].Detail);
            Assert.IsFalse(vm.IsRunning);
        }

        [TestMethod]
        public void NgRowsOpenAndShowAdvice_OkRowsCannotOpen()
        {
            var vm = Vm(FakeCheck.Returns("D-01", CheckResult.Ok()),
                        FakeCheck.Returns("D-04", CheckResult.Warning("VPN を切って")),
                        FakeCheck.Returns("D-07", CheckResult.Ng("入れ直して")));

            vm.RunAsync().Wait();

            Assert.IsFalse(vm.Rows[0].CanExpand);
            Assert.IsTrue(vm.Rows[1].CanExpand);
            Assert.IsFalse(vm.Rows[1].IsExpanded, "注意は閉じておき、押すと開く");
            Assert.IsTrue(vm.Rows[2].IsExpanded, "NG は最初から開いておく");
            Assert.AreEqual("入れ直して", vm.Rows[2].Advice);

            vm.Rows[1].IsExpanded = true;
            Assert.IsTrue(vm.Rows[1].IsExpanded);
            vm.Rows[0].IsExpanded = true;
            Assert.IsFalse(vm.Rows[0].IsExpanded, "OK の行は開かない");
        }

        [TestMethod]
        public void ActionButton_OnlyForNgWithAction()
        {
            var raised = 0;
            var vm = Vm(FakeCheck.Returns("D-02", CheckResult.Ng("プライベートに"), "設定を開く"),
                        FakeCheck.Returns("D-03", CheckResult.Ng("許可して")));
            vm.NetworkSettingsRequested += (s, e) => raised++;

            vm.RunAsync().Wait();

            Assert.IsTrue(vm.Rows[0].HasAction);
            Assert.AreEqual("設定を開く", vm.Rows[0].ActionText);
            Assert.IsFalse(vm.Rows[1].HasAction);
            vm.Rows[0].ActionCommand.Execute(null);
            Assert.AreEqual(1, raised);
        }

        [TestMethod]
        public void Summary_CountsNgAndWarnings()
        {
            var vm = Vm(FakeCheck.Returns("D-01", CheckResult.Ok()),
                        FakeCheck.Returns("D-04", CheckResult.Warning("a")),
                        FakeCheck.Returns("D-07", CheckResult.Ng("b")));
            Assert.AreEqual("", vm.Summary, "点検前");

            vm.RunAsync().Wait();

            Assert.AreEqual("NG が 1 件、注意が 1 件あります。行を開くと対処を読めます。", vm.Summary);
        }

        [TestMethod]
        public void Summary_AllOk()
        {
            var vm = Vm(FakeCheck.Returns("D-01", CheckResult.Ok()));
            vm.RunAsync().Wait();
            Assert.AreEqual("問題は見つかりませんでした。", vm.Summary);
        }

        [TestMethod]
        public void SlowCheck_TimesOutAsUnknownAndNextStillRuns()
        {
            var release = new ManualResetEventSlim();
            var vm = Vm(new FakeCheck("D-05", "受信名の公開", c => Task.Run(() =>
                        {
                            release.Wait(5000);
                            return CheckResult.Ok();
                        })),
                        FakeCheck.Returns("D-06", CheckResult.Ok()));
            try
            {
                vm.RunAsync().Wait();

                Assert.AreEqual(CheckRowState.Warning, vm.Rows[0].State);
                Assert.AreEqual("確認できませんでした", vm.Rows[0].Detail);
                Assert.AreEqual(CheckRowState.Ok, vm.Rows[1].State);
            }
            finally
            {
                release.Set();
            }
        }

        [TestMethod]
        public void ThrowingCheck_IsUnknown()
        {
            var vm = Vm(new FakeCheck("D-03", "ファイアウォールの許可", c => throw new InvalidOperationException("COM")),
                        new FakeCheck("D-04", "VPN", c => Task.FromResult<CheckResult>(null)));

            vm.RunAsync().Wait();

            Assert.AreEqual("確認できませんでした", vm.Rows[0].Detail);
            Assert.AreEqual("確認できませんでした", vm.Rows[1].Detail);
        }

        [TestMethod]
        public void Copy_UsesDesignFormat()
        {
            string copied = null;
            var vm = Vm(new FakeCheck("D-01", "ネットワーク接続", c => Task.FromResult(CheckResult.Ok())),
                        new FakeCheck("D-02", "ネットワークの種類", c => Task.FromResult(CheckResult.Ng("x", "パブリック（home-5G）"))));
            vm.CopyToClipboard = t => copied = t;
            vm.RunAsync().Wait();

            vm.CopyCommand.Execute(null);

            Assert.AreEqual(
                "MadoCast 1.0.0 / Windows 11 26100 / 2026-12-07 21:15\r\n" +
                "D-01 ネットワーク接続 OK\r\n" +
                "D-02 ネットワークの種類 NG パブリック（home-5G）\r\n" +
                @"ログ: C:\Users\a\AppData\Local\MadoCast\logs" + "\r\n",
                copied);
            Assert.IsTrue(vm.Copied);
        }

        [TestMethod]
        public void Rerun_ClearsPreviousResults()
        {
            var calls = 0;
            var vm = Vm(new FakeCheck("D-01", "ネットワーク接続", c => Task.FromResult(++calls == 1 ? CheckResult.Ng("x") : CheckResult.Ok())));
            vm.RunAsync().Wait();
            Assert.AreEqual(CheckRowState.Ng, vm.Rows[0].State);

            vm.RunAsync().Wait();

            Assert.AreEqual(CheckRowState.Ok, vm.Rows[0].State);
            Assert.AreEqual(2, calls);
        }

        [TestMethod]
        public void Report_UncheckedRowsSayNotChecked()
        {
            var vm = Vm(FakeCheck.Returns("D-01", CheckResult.Ok()));

            StringAssert.Contains(vm.BuildReport(), "D-01 項目 D-01 未点検");
        }
    }
}
