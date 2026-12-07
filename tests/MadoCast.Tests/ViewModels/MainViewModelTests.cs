using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using MadoCast.Engine;
using MadoCast.Services;
using MadoCast.Tests.Engine;
using MadoCast.ViewModels;
using MadoCast.Views;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.ViewModels
{
    /// <summary>
    /// S-01 メイン画面の表示（外部設計 5 章の状態ごとの表と項目表）。
    /// ReceiverController は本物を使い、OS の部分は ReceiverRig の偽物で動かす。
    /// </summary>
    [TestClass]
    public class MainViewModelTests
    {
        private ReceiverRig _r;
        private MainViewModel _vm;

        [TestInitialize]
        public void Setup()
        {
            _r = new ReceiverRig();
            _vm = new MainViewModel(_r.Controller, () => _r.Settings, _r.Scheduler, () => _r.Clock, "1.0.0");
        }

        private void Press()
        {
            Assert.IsTrue(_vm.StartStopCommand.CanExecute(null), "開始/停止ボタンが押せない");
            _vm.StartStopCommand.Execute(null);
            _r.Scheduler.RunAll();
        }

        [TestMethod]
        public void SettingsReset_ShowsE06UntilStart()
        {
            _vm.ShowError(MessageTexts.E06SettingsReset);

            Assert.AreEqual(MessageTexts.E06SettingsReset, _vm.GuideText, "案内文の場所に出す（外部設計 8 章）");
            Assert.IsTrue(_vm.IsShowingError);
            Assert.AreEqual(ReceiverState.Stopped, _vm.State, "受信の状態は変えない");
            Assert.AreEqual("停止中", _vm.BadgeText);

            Press();

            Assert.IsFalse(_vm.IsShowingError, "「開始」で消える");
            Assert.AreNotEqual(MessageTexts.E06SettingsReset, _vm.GuideText);
        }

        private FakeScheduler.FakeTimer Timer(TimeSpan delay)
        {
            return _r.Scheduler.Timers.LastOrDefault(t => !t.Disposed && t.Delay == delay);
        }

        private void ToRecording()
        {
            _vm.RecordEnabled = true;
            Press();
            _r.Listen();
            _r.Connect();
        }

        // ------------------------------------------------ 状態ごとの表示（状態の表の 6 行）

        [TestMethod]
        public void Stopped_ShowsStartGuide()
        {
            Assert.AreEqual(BadgeKind.Idle, _vm.BadgeKind);
            Assert.AreEqual("停止中", _vm.BadgeText);
            Assert.AreEqual("「開始」を押すと iPhone からこのパソコンを選べるようになります", _vm.GuideText);
            Assert.AreEqual("▶ 開始", _vm.StartStopText);
            Assert.IsTrue(_vm.IsStartAction);
            Assert.IsTrue(_vm.CanStartStop);
            Assert.IsFalse(_vm.IsShowingError);
            Assert.IsTrue(_vm.CanToggleRecording);
            Assert.AreEqual("v1.0.0", _vm.VersionText);
        }

        [TestMethod]
        public void Starting_StopCannotBePressed()
        {
            Press();

            Assert.AreEqual(ReceiverState.Starting, _vm.State);
            Assert.AreEqual(BadgeKind.Idle, _vm.BadgeKind, "準備中はグレー");
            Assert.AreEqual("準備中", _vm.BadgeText);
            Assert.AreEqual("準備しています…", _vm.GuideText);
            Assert.AreEqual("■ 停止", _vm.StartStopText);
            Assert.IsFalse(_vm.CanStartStop);
            Assert.IsFalse(_vm.StartStopCommand.CanExecute(null));
            Assert.IsFalse(_vm.CanToggleRecording);
        }

        [TestMethod]
        public void Listening_ShowsReceiverNameInGuide()
        {
            _r.Settings.ReceiverName = "Living PC";
            Press();
            _r.Listen();

            Assert.AreEqual(BadgeKind.Listening, _vm.BadgeKind);
            Assert.AreEqual("受信待ち", _vm.BadgeText);
            Assert.AreEqual("iPhone の「画面ミラーリング」で「Living PC」を選んでください", _vm.GuideText);
            Assert.AreEqual("■ 停止", _vm.StartStopText);
            Assert.IsFalse(_vm.IsStartAction);
            Assert.IsTrue(_vm.CanStartStop);
            Assert.IsTrue(_vm.CanToggleRecording);
        }

        [TestMethod]
        public void Connected_ShowsFullScreenHint()
        {
            Press();
            _r.Listen();
            _r.Connect();

            Assert.AreEqual(BadgeKind.Connected, _vm.BadgeKind);
            Assert.AreEqual("接続中", _vm.BadgeText);
            Assert.AreEqual("映しています。全画面は映像を選んで Alt+Enter", _vm.GuideText);
            Assert.IsFalse(_vm.CanToggleRecording, "接続中は録画を切り替えられない");
        }

        [TestMethod]
        public void Recording_ShowsElapsedTimeAndFolder()
        {
            ToRecording();

            Assert.AreEqual(BadgeKind.Recording, _vm.BadgeKind);
            Assert.AreEqual("録画中 00:00:00", _vm.BadgeText);
            Assert.AreEqual(@"録画しています。切断すると保存します（保存先: ビデオ\MadoCast）", _vm.GuideText);

            _r.Clock = ReceiverRig.Now + new TimeSpan(0, 12, 34);
            Timer(TimeSpan.FromSeconds(1)).Fire();

            Assert.AreEqual("00:12:34", _vm.ElapsedText);
            Assert.AreEqual("録画中 00:12:34", _vm.BadgeText);
            Assert.IsNotNull(Timer(TimeSpan.FromSeconds(1)), "1 秒ごとに更新し続ける");
        }

        [TestMethod]
        public void Recording_ElapsedTimerStopsAfterDisconnect()
        {
            ToRecording();
            _r.Disconnect();

            Assert.IsNull(Timer(TimeSpan.FromSeconds(1)));
            Assert.AreEqual("", _vm.ElapsedText);
        }

        [TestMethod]
        public void Recording_CustomFolderIsShownAsIs()
        {
            _r.Settings.RecordingFolder = @"D:\録画";
            ToRecording();

            StringAssert.EndsWith(_vm.GuideText, @"（保存先: D:\録画）");
        }

        [TestMethod]
        public void Error_ShowsMessageWithDiagnoseAndRetry()
        {
            _r.NextEngineStartThrows = ReceiverRig.FileNotFound();
            Press();

            Assert.AreEqual(ReceiverState.Error, _vm.State);
            Assert.AreEqual(BadgeKind.Error, _vm.BadgeKind);
            Assert.AreEqual("エラー", _vm.BadgeText);
            Assert.AreEqual(MessageTexts.E01FilesMissing, _vm.GuideText);
            Assert.IsTrue(_vm.IsShowingError, "「診断する」ボタンを出す");
            Assert.AreEqual("▶ 開始", _vm.StartStopText, "再試行");
            Assert.IsTrue(_vm.CanStartStop);
        }

        [TestMethod]
        public void Error_RetryClearsMessage()
        {
            _r.NextEngineStartThrows = ReceiverRig.FileNotFound();
            Press();
            _r.NextEngineStartThrows = null;

            Press();

            Assert.AreEqual(ReceiverState.Starting, _vm.State);
            Assert.AreEqual("準備しています…", _vm.GuideText);
            Assert.IsFalse(_vm.IsShowingError);
        }

        [TestMethod]
        public void EngineCrash_ShowsE04()
        {
            Press();
            _r.Listen();
            _r.Crash();

            Assert.AreEqual(MessageTexts.E04EngineStopped, _vm.GuideText);
        }

        // ------------------------------------------------ 受信を続けたままのエラー（M-E05）

        [TestMethod]
        public void RecordingNotSaved_ShownWhileListeningUntilNextConnection()
        {
            _r.Recording.NextSave = FakeRecording.Fail();
            ToRecording();
            _r.Disconnect();

            Assert.AreEqual(ReceiverState.Listening, _vm.State, "受信は続ける");
            Assert.AreEqual(BadgeKind.Listening, _vm.BadgeKind);
            Assert.AreEqual(MessageTexts.E05RecordingNotSaved, _vm.GuideText);
            Assert.IsTrue(_vm.IsShowingError);

            _r.Recording.NextSave = FakeRecording.Ok();
            _r.Connect();

            Assert.IsFalse(_vm.IsShowingError, "次の接続で案内文に戻す");
            Assert.AreEqual(BadgeKind.Recording, _vm.BadgeKind);
        }

        [TestMethod]
        public void RecordingNotSaved_ClearedByUserAction()
        {
            _r.Recording.NextSave = FakeRecording.Fail();
            ToRecording();
            _r.Disconnect();

            Press();  // 停止

            Assert.AreEqual(ReceiverState.Stopped, _vm.State);
            Assert.IsFalse(_vm.IsShowingError);
        }

        // ------------------------------------------------ 5 PIN

        [TestMethod]
        public void Pin_None_ShowsNashi()
        {
            Press();
            _r.Listen();

            Assert.IsFalse(_vm.IsPinLarge);
            Assert.AreEqual("なし", _vm.PinText);
            Assert.AreEqual("PIN", _vm.PinLabel);
        }

        [TestMethod]
        public void Pin_Fixed_LargeOnlyWhileListening()
        {
            _r.Settings.PinMode = PinMode.Fixed;
            _r.Settings.FixedPin = "1234";

            Assert.IsFalse(_vm.IsPinLarge);
            Assert.AreEqual("受信待ちの間に表示します", _vm.PinText);

            Press();
            _r.Listen();
            Assert.IsTrue(_vm.IsPinLarge);
            Assert.AreEqual("1234", _vm.PinText);
            Assert.AreEqual("PIN（iPhone に入力）", _vm.PinLabel, "画面図どおり入力先を添える");

            _r.Connect();
            Assert.IsFalse(_vm.IsPinLarge, "接続したら大きく出さない");
        }

        [TestMethod]
        public void Pin_Random_ShowsSessionPin()
        {
            _r.Settings.PinMode = PinMode.Random;
            Press();
            _r.Listen();

            Assert.IsTrue(_vm.IsPinLarge);
            Assert.AreEqual("0042", _vm.PinText);
        }

        // ------------------------------------------------ 6 録画する

        [TestMethod]
        public void RecordSwitch_WhileListening_RestartsWithMp4()
        {
            Press();
            _r.Listen();

            _vm.RecordEnabled = true;
            _r.Scheduler.RunAll();

            Assert.IsTrue(_vm.RecordEnabled);
            Assert.AreEqual(2, _r.Engines.Count);
            Assert.AreEqual("rec", _r.Engine.ValueOf("-mp4"));
        }

        [TestMethod]
        public void RecordSwitch_WhileConnected_IsRefused()
        {
            Press();
            _r.Listen();
            _r.Connect();
            var changed = new List<string>();
            ((INotifyPropertyChanged)_vm).PropertyChanged += (s, e) => changed.Add(e.PropertyName);

            _vm.RecordEnabled = true;

            Assert.IsFalse(_vm.RecordEnabled);
            CollectionAssert.Contains(changed, nameof(MainViewModel.RecordEnabled), "スイッチを元に戻すために知らせる");
        }

        // ------------------------------------------------ お知らせ（M-I01・M-I02）

        [TestMethod]
        public void RecordingSaved_ShowsToastWithOpenFolder()
        {
            string shown = null;
            _vm.ShowFileRequested += (s, path) => shown = path;
            _r.Recording.NextSave = FakeRecording.Ok(@"C:\Videos\MadoCast\MadoCast_20261207_211530.mp4");
            ToRecording();
            _r.Disconnect();

            Assert.IsTrue(_vm.IsToastVisible);
            Assert.AreEqual("録画を保存しました（MadoCast_20261207_211530.mp4）。", _vm.ToastText);
            Assert.AreEqual("フォルダを開く", _vm.ToastActionText);
            Assert.IsTrue(_vm.HasToastAction);

            _vm.ToastActionCommand.Execute(null);

            Assert.AreEqual(@"C:\Videos\MadoCast\MadoCast_20261207_211530.mp4", shown);
            Assert.IsFalse(_vm.IsToastVisible, "押したら閉じる");
        }

        [TestMethod]
        public void Toast_HidesAfter5Seconds()
        {
            _vm.ShowToast(MessageTexts.I03AppliesNextStart);

            Assert.IsTrue(_vm.IsToastVisible);
            Assert.IsFalse(_vm.HasToastAction);
            Assert.IsFalse(_vm.ToastActionCommand.CanExecute(null));
            Assert.AreEqual(TimeSpan.FromSeconds(5), MainViewModel.ToastDuration);

            Timer(MainViewModel.ToastDuration).Fire();

            Assert.IsFalse(_vm.IsToastVisible);
            Assert.IsNull(_vm.ToastText);
        }

        [TestMethod]
        public void Toast_NewOneReplacesOldAndRestartsTimer()
        {
            _vm.ShowToast("1 つ目");
            var first = Timer(MainViewModel.ToastDuration);

            _vm.ShowToast("2 つ目");

            Assert.IsTrue(first.Disposed);
            Assert.AreEqual("2 つ目", _vm.ToastText);
        }

        [TestMethod]
        public void SinkSwitched_ShowsToast()
        {
            _r.Settings.VideoSink = VideoSink.Auto;
            _r.Graphics.D3D12 = false;

            Press();

            Assert.AreEqual(MessageTexts.I02SinkSwitched, _vm.ToastText);
        }

        // ------------------------------------------------ 受信名と設定の反映

        [TestMethod]
        public void ReceiverName_GuideKeepsNameUsedAtStart()
        {
            _r.Settings.ReceiverName = "Before";
            Press();
            _r.Listen();

            _r.Settings.ReceiverName = "After";
            _vm.RefreshSettings();

            Assert.AreEqual("After", _vm.ReceiverName, "項目 4 は設定の値");
            StringAssert.Contains(_vm.GuideText, "「Before」", "案内文は uxplay.exe に渡した名前（次の開始から反映）");
        }

        [TestMethod]
        public void SettingsSaved_WhileReceiving_ShowsI03()
        {
            Press();
            _r.Listen();

            _vm.OnSettingsSaved();

            Assert.AreEqual(MessageTexts.I03AppliesNextStart, _vm.ToastText);
        }

        [TestMethod]
        public void SettingsSaved_WhileStopped_NoToastAndNameUpdated()
        {
            _r.Settings = new AppSettings { ReceiverName = "Living PC" };

            _vm.OnSettingsSaved();

            Assert.IsFalse(_vm.IsToastVisible);
            Assert.AreEqual("Living PC", _vm.ReceiverName);
        }

        // ------------------------------------------------ ×

        [TestMethod]
        public void Close_WhileRecording_CancelKeepsReceiving()
        {
            ToRecording();
            _r.Prompts.StopRecordingAnswer = false;

            Assert.IsFalse(_r.Run(_vm.CloseAsync()));
            Assert.AreEqual(ReceiverState.Recording, _vm.State);
        }

        [TestMethod]
        public void Close_WhileListening_StopsEngine()
        {
            Press();
            _r.Listen();

            Assert.IsTrue(_r.Run(_vm.CloseAsync()));
            Assert.IsTrue(_r.Engine.HasExited);
        }

        [TestMethod]
        public void RecordingFolderText_EmptyMeansVideosMadoCast()
        {
            Assert.AreEqual(@"ビデオ\MadoCast", MainViewModel.RecordingFolderText(""));
            Assert.AreEqual(@"ビデオ\MadoCast", MainViewModel.RecordingFolderText(null));
            Assert.AreEqual(@"E:\rec", MainViewModel.RecordingFolderText(@"E:\rec"));
        }
    }
}
