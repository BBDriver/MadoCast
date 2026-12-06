using System;
using System.Linq;
using System.Net;
using MadoCast.Engine;
using MadoCast.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Engine
{
    /// <summary>
    /// 内部設計 5 章の遷移表を 1 行ずつ確かめる。OS と画面に触れる部品はすべて偽物（ReceiverFakes.cs）。
    /// テスト名の「行 n」は遷移表の上からの行番号。
    /// </summary>
    [TestClass]
    public class ReceiverControllerTests
    {
        // ------------------------------------------------ 行 1: 停止中 / エラー + 開始ボタン

        [TestMethod]
        public void Row1_Start_LaunchesEngineAndWaits()
        {
            var r = new ReceiverRig();

            r.Start();

            Assert.AreEqual(ReceiverState.Starting, r.State);
            Assert.AreEqual(1, r.Engines.Count);
            Assert.AreEqual(r.Engine.ProcessId, r.Monitor.ProcessId, "起動した uxplay.exe の PID で接続を見る");
            Assert.IsTrue(r.Monitor.Started);
            Assert.AreEqual(ReceiverController.ListenTimeout, r.Scheduler.ActiveTimer.Delay);
            Assert.AreEqual("d3d12videosink", r.Engine.ValueOf("-vs"));
            Assert.IsNull(r.Engine.ValueOf("-mp4"));
            Assert.AreEqual(r.Engine.WorkingDirectory, r.Engine.Environment["HOME"]);
            Assert.AreEqual(0, r.Prompts.PublicAsked);
        }

        [TestMethod]
        public void Row1_Start_NoNetwork_ShowsWarningAndStaysStopped()
        {
            var r = new ReceiverRig();
            r.Network.Status = NetworkStatus.Disconnected;

            r.Start();

            Assert.AreEqual(ReceiverState.Stopped, r.State);
            Assert.AreEqual(1, r.Prompts.NoNetworkShown, "M-W02");
            Assert.AreEqual(0, r.Engines.Count);
        }

        [DataTestMethod]
        [DataRow(true, ReceiverState.Starting)]
        [DataRow(false, ReceiverState.Stopped)]
        public void Row1_Start_PublicNetwork_AsksFirst(bool answer, ReceiverState expected)
        {
            var r = new ReceiverRig();
            r.Network.Status = NetworkStatus.Public;
            r.Prompts.PublicAnswer = answer;

            r.Start();

            Assert.AreEqual(1, r.Prompts.PublicAsked, "M-W01");
            Assert.AreEqual(expected, r.State);
            Assert.AreEqual(answer ? 1 : 0, r.Engines.Count);
        }

        [TestMethod]
        public void Row1_Start_PortInUse_IsErrorE02WithoutLaunching()
        {
            var r = new ReceiverRig();
            r.NetTables.Tcp.Add(new TcpEntry(4321, TcpState.Listen, IPAddress.Any, 38701, IPAddress.Any, 0));

            r.Start();

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(ReceiverMessageId.PortInUse, r.Controller.LastError);
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.PortInUse }, r.MessageIds);
            StringAssert.Contains(r.Messages[0].Detail, "PID 4321");
            Assert.AreEqual(0, r.Engines.Count);
        }

        [TestMethod]
        public void Row1_Start_EngineMissing_IsErrorE01()
        {
            var r = new ReceiverRig { NextEngineStartThrows = ReceiverRig.FileNotFound() };

            r.Start();

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(ReceiverMessageId.FilesMissing, r.Controller.LastError);
            Assert.IsTrue(r.Engine.Disposed);
            Assert.AreEqual(0, r.Monitors.Count);
        }

        [TestMethod]
        public void Row1_StartFromError_Retries()
        {
            var r = new ReceiverRig();
            r.NetTables.Tcp.Add(new TcpEntry(4321, TcpState.Listen, IPAddress.Any, 38701, IPAddress.Any, 0));
            r.Start();
            r.NetTables.Tcp.Clear();

            r.Start();

            Assert.AreEqual(ReceiverState.Starting, r.State);
            Assert.IsNull(r.Controller.LastError);
        }

        [TestMethod]
        public void Row1_Start_WithRecording_RescuesLeftoversAndPassesMp4()
        {
            var r = new ReceiverRig();
            r.Run(r.Controller.SetRecordEnabledAsync(true));

            r.Start();

            Assert.AreEqual(1, r.Recording.RescueCalls);
            Assert.AreEqual("rec", r.Engine.ValueOf("-mp4"));
        }

        // ------------------------------------------------ 行 2: 起動中 + 待ち受け開始

        [DataTestMethod]
        [DataRow(PinMode.None, null)]
        [DataRow(PinMode.Fixed, "1234")]
        [DataRow(PinMode.Random, "0042")]
        public void Row2_ListeningStarted_ShowsPin(PinMode mode, string expectedPin)
        {
            var r = new ReceiverRig();
            r.Settings.PinMode = mode;

            r.Listening();

            Assert.AreEqual(ReceiverState.Listening, r.State);
            Assert.AreEqual(expectedPin, r.Controller.DisplayPin);
            Assert.IsTrue(r.Scheduler.Timers.All(t => t.Disposed), "待ち受けの時間切れは取り消す");
            if (expectedPin != null) Assert.AreEqual(expectedPin, r.Engine.ValueOf("-pin"));
        }

        [TestMethod]
        public void Row2_PinIsNotWrittenToLog()
        {
            var r = new ReceiverRig();
            r.Settings.PinMode = PinMode.Fixed;
            r.Settings.FixedPin = "8642";

            r.Start();

            Assert.IsFalse(r.Logs.Any(l => l.Contains("8642")), "固定 PIN はログに残さない");
            Assert.IsTrue(r.Logs.Any(l => l.Contains("-pin ****")));
        }

        // ------------------------------------------------ 行 3: 起動中 + 30 秒たっても待ち受けない / 起動直後に終了

        [TestMethod]
        public void Row3_ListenTimeout_StopsEngineAndIsErrorE04()
        {
            var r = new ReceiverRig();
            r.Start();

            r.Scheduler.ActiveTimer.Fire();
            r.Scheduler.RunAll();

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(ReceiverMessageId.EngineStopped, r.Controller.LastError);
            Assert.AreEqual(1, r.Engine.StopCalls);
            Assert.IsTrue(r.Monitor.Disposed);
        }

        [DataTestMethod]
        [DataRow(@"rec cannot be written to:", ReceiverMessageId.RecordingNotSaved)]
        [DataRow("Required gstreamer plugin 'autodetect' not found", ReceiverMessageId.FilesMissing)]
        [DataRow("some unknown failure", ReceiverMessageId.EngineStopped)]
        public void Row3_ExitDuringStartup_IsClassifiedFromOutput(string line, ReceiverMessageId expected)
        {
            var r = new ReceiverRig();
            r.Start();

            r.Output(line);
            r.Crash(1);

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(expected, r.Controller.LastError);
            StringAssert.Contains(r.Messages.Last().Detail, line, "ログ用の補足に最後の出力を残す");
        }

        // ------------------------------------------------ 行 4: 受信待ち + 「録画する」の切替え

        [TestMethod]
        public void Row4_ToggleRecordingWhileListening_RestartsWithMp4()
        {
            var r = new ReceiverRig().Listening();
            var first = r.Engine;

            r.Run(r.Controller.SetRecordEnabledAsync(true));

            Assert.AreEqual(1, first.StopCalls);
            Assert.IsTrue(first.Disposed);
            Assert.AreEqual(2, r.Engines.Count);
            Assert.AreEqual("rec", r.Engine.ValueOf("-mp4"));
            Assert.AreEqual(ReceiverState.Starting, r.State);

            r.Listen();
            r.Run(r.Controller.SetRecordEnabledAsync(false));
            Assert.IsNull(r.Engine.ValueOf("-mp4"));
            Assert.AreEqual(3, r.Engines.Count);
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Row4_ToggleRecordingWhileStoppedOrError_OnlyChangesFlag(bool error)
        {
            var r = new ReceiverRig();
            if (error)
            {
                r.NetTables.Tcp.Add(new TcpEntry(4321, TcpState.Listen, IPAddress.Any, 38701, IPAddress.Any, 0));
                r.Start();
            }

            r.Run(r.Controller.SetRecordEnabledAsync(true));

            Assert.IsTrue(r.Controller.RecordEnabled);
            Assert.AreEqual(0, r.Engines.Count);
        }

        [TestMethod]
        public void Row4_ToggleRecordingWhileConnected_IsIgnored()
        {
            var r = new ReceiverRig().Listening();
            r.Connect();

            Assert.IsFalse(r.Controller.CanToggleRecording);
            r.Run(r.Controller.SetRecordEnabledAsync(true));

            Assert.IsFalse(r.Controller.RecordEnabled);
            Assert.AreEqual(1, r.Engines.Count);
            Assert.AreEqual(ReceiverState.Connected, r.State);
        }

        // ------------------------------------------------ 行 5: 受信待ち + 接続

        [TestMethod]
        public void Row5_Connect_WithoutRecording_IsConnected()
        {
            var r = new ReceiverRig().Listening();

            r.Connect();

            Assert.AreEqual(ReceiverState.Connected, r.State);
            Assert.IsNull(r.Controller.RecordingStartedAt);
        }

        [TestMethod]
        public void Row5_Connect_WithRecording_IsRecordingFromConnectionTime()
        {
            var r = new ReceiverRig();
            r.Run(r.Controller.SetRecordEnabledAsync(true));
            r.Listening();
            r.Clock = ReceiverRig.Now.AddMinutes(3);

            r.Connect();

            Assert.AreEqual(ReceiverState.Recording, r.State);
            Assert.AreEqual(ReceiverRig.Now.AddMinutes(3), r.Controller.RecordingStartedAt);
        }

        // ------------------------------------------------ 行 6: 接続中 / 録画中 + 切断

        [TestMethod]
        public void Row6_DisconnectWhileConnected_BackToListening()
        {
            var r = new ReceiverRig().Listening();
            r.Connect();

            r.Disconnect();

            Assert.AreEqual(ReceiverState.Listening, r.State);
            Assert.AreEqual(0, r.Recording.SaveCalls.Count);
            Assert.AreEqual(0, r.Messages.Count);
        }

        [TestMethod]
        public void Row6_DisconnectWhileRecording_SavesAndNotifiesI01()
        {
            var r = new ReceiverRig().RecordingConnected();

            r.Disconnect();

            Assert.AreEqual(ReceiverState.Listening, r.State);
            CollectionAssert.AreEqual(new[] { ReceiverRig.Now }, r.Recording.SaveCalls, "接続開始時刻でファイル名を付ける");
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.RecordingSaved }, r.MessageIds);
            StringAssert.EndsWith(r.Messages[0].Detail, "MadoCast_20261207_211530.mp4");
            Assert.AreEqual(1, r.Engines.Count, "受信は続ける（次の接続も録画する）");
        }

        [TestMethod]
        public void Row6_SaveFails_ShowsE05ButKeepsListening()
        {
            var r = new ReceiverRig().RecordingConnected();
            r.Recording.NextSave = FakeRecording.Fail();

            r.Disconnect();

            Assert.AreEqual(ReceiverState.Listening, r.State);
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.RecordingNotSaved }, r.MessageIds);
            Assert.IsTrue(r.Messages[0].IsError);
        }

        [TestMethod]
        public void Row6_ReconnectAfterSave_RecordsAgain()
        {
            var r = new ReceiverRig().RecordingConnected();
            r.Disconnect();
            r.Clock = ReceiverRig.Now.AddMinutes(10);

            r.Connect();
            r.Disconnect();

            CollectionAssert.AreEqual(new[] { ReceiverRig.Now, ReceiverRig.Now.AddMinutes(10) }, r.Recording.SaveCalls);
        }

        // ------------------------------------------------ 行 7: 受信待ち / 接続中 + 停止ボタン

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Row7_Stop_StopsEngine(bool connected)
        {
            var r = new ReceiverRig().Listening();
            if (connected) r.Connect();

            r.Run(r.Controller.StopAsync());

            Assert.AreEqual(ReceiverState.Stopped, r.State);
            Assert.AreEqual(1, r.Engine.StopCalls);
            Assert.IsTrue(r.Engine.Disposed);
            Assert.IsTrue(r.Monitor.Disposed);
            Assert.IsNull(r.Controller.DisplayPin);
            Assert.AreEqual(0, r.Prompts.StopRecordingAsked);
            Assert.AreEqual(0, r.Messages.Count, "止めたときの終了通知を異常終了として扱わない");
        }

        // ------------------------------------------------ 行 8: 録画中 + 停止ボタン / ×ボタン

        [TestMethod]
        public void Row8_StopWhileRecording_Cancel_KeepsRecording()
        {
            var r = new ReceiverRig().RecordingConnected();
            r.Prompts.StopRecordingAnswer = false;

            r.Run(r.Controller.StopAsync());

            Assert.AreEqual(1, r.Prompts.StopRecordingAsked, "M-W03");
            Assert.AreEqual(ReceiverState.Recording, r.State);
            Assert.AreEqual(0, r.Engine.StopCalls);
            Assert.IsFalse(r.Controller.IsBusy);
        }

        [TestMethod]
        public void Row8_StopWhileRecording_Save_StopsAndSaves()
        {
            var r = new ReceiverRig().RecordingConnected();

            r.Run(r.Controller.StopAsync());

            Assert.AreEqual(ReceiverState.Stopped, r.State);
            Assert.AreEqual(1, r.Engine.StopCalls);
            Assert.AreEqual(1, r.Recording.SaveCalls.Count);
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.RecordingSaved }, r.MessageIds);
        }

        [TestMethod]
        public void Row8_StopWhileRecording_Killed_WarnsRecordingMayBeBroken()
        {
            var r = new ReceiverRig { NextEngineStopResult = StopResult.Killed };
            r.RecordingConnected();

            r.Run(r.Controller.StopAsync());

            Assert.AreEqual(ReceiverState.Stopped, r.State);
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.RecordingNotSaved }, r.MessageIds, "強制終了した録画は壊れている可能性がある（M-E05）");
        }

        [TestMethod]
        public void Row8_CloseWindowWhileRecording_Cancel_DoesNotClose()
        {
            var r = new ReceiverRig().RecordingConnected();
            r.Prompts.StopRecordingAnswer = false;

            Assert.IsFalse(r.Run(r.Controller.ShutdownAsync()));
            Assert.AreEqual(ReceiverState.Recording, r.State);
        }

        [TestMethod]
        public void Row8_CloseWindowWhileRecording_Save_StopsSavesAndCloses()
        {
            var r = new ReceiverRig().RecordingConnected();

            Assert.IsTrue(r.Run(r.Controller.ShutdownAsync()));
            Assert.AreEqual(ReceiverState.Stopped, r.State);
            Assert.AreEqual(1, r.Recording.SaveCalls.Count);
        }

        [DataTestMethod]
        [DataRow(ReceiverState.Stopped)]
        [DataRow(ReceiverState.Starting)]
        [DataRow(ReceiverState.Listening)]
        [DataRow(ReceiverState.Connected)]
        public void CloseWindow_NotRecording_StopsWithoutAsking(ReceiverState state)
        {
            var r = new ReceiverRig();
            if (state != ReceiverState.Stopped) r.Start();
            if (state == ReceiverState.Listening || state == ReceiverState.Connected) r.Listen();
            if (state == ReceiverState.Connected) r.Connect();

            Assert.IsTrue(r.Run(r.Controller.ShutdownAsync()));
            Assert.AreEqual(0, r.Prompts.StopRecordingAsked);
            Assert.AreEqual(ReceiverState.Stopped, r.State);
            Assert.IsTrue(r.Engines.All(e => e.Disposed));
        }

        // ------------------------------------------------ 行 9: 受信待ち / 接続中 / 録画中 + 異常終了

        [DataTestMethod]
        [DataRow(ReceiverState.Listening)]
        [DataRow(ReceiverState.Connected)]
        public void Row9_CrashWhileReceiving_IsErrorE04(ReceiverState state)
        {
            var r = new ReceiverRig().Listening();
            if (state == ReceiverState.Connected) r.Connect();

            r.Crash(3);

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(ReceiverMessageId.EngineStopped, r.Controller.LastError);
            Assert.IsTrue(r.Monitor.Disposed);
            Assert.AreEqual(0, r.Recording.SaveCalls.Count);
        }

        [TestMethod]
        public void Row9_CrashWhileRecording_TriesToSaveThenE04()
        {
            var r = new ReceiverRig().RecordingConnected();

            r.Crash(3);

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(1, r.Recording.SaveCalls.Count);
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.RecordingSaved, ReceiverMessageId.EngineStopped }, r.MessageIds);
        }

        // ------------------------------------------------ 5 章「自動」の切替え

        [TestMethod]
        public void Auto_NoD3D12_StartsWithD3D11AndNotifiesI02()
        {
            var r = new ReceiverRig();
            r.Graphics.D3D12 = false;

            r.Start();

            Assert.AreEqual("d3d11videosink", r.Engine.ValueOf("-vs"));
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.SinkSwitched }, r.MessageIds);
        }

        [TestMethod]
        public void Auto_VideoErrorOnD3D12_RestartsWithD3D11_ThenI02WhenListening()
        {
            var r = new ReceiverRig().Listening();
            r.Connect();

            r.Output("GStreamer error (video): d3d12videosink_h264 Failed to create device");

            Assert.AreEqual(2, r.Engines.Count);
            Assert.AreEqual(1, r.Engines[0].StopCalls, "uxplay.exe は映像のエラーで終わらないことがあるので、こちらから止める");
            Assert.AreEqual("d3d11videosink", r.Engine.ValueOf("-vs"));
            Assert.AreEqual(ReceiverState.Starting, r.State);
            Assert.AreEqual(0, r.Messages.Count, "M-I02 は受信待ちに戻ってから");

            r.Listen();
            CollectionAssert.AreEqual(new[] { ReceiverMessageId.SinkSwitched }, r.MessageIds);

            // セッションの間は d3d11 を覚えている
            r.Run(r.Controller.StopAsync());
            r.Start();
            Assert.AreEqual("d3d11videosink", r.Engine.ValueOf("-vs"));
        }

        [TestMethod]
        public void Auto_VideoErrorOnD3D11_IsErrorE03()
        {
            var r = new ReceiverRig();
            r.Graphics.D3D12 = false;
            r.Listening();
            r.Messages.Clear();

            r.Output("GStreamer error (video): d3d11videosink_h264 something");

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(ReceiverMessageId.VideoFailed, r.Controller.LastError);
            Assert.AreEqual(1, r.Engines.Count);
        }

        [TestMethod]
        public void ExplicitD3D12_VideoError_IsErrorE03WithoutSwitching()
        {
            var r = new ReceiverRig();
            r.Settings.VideoSink = VideoSink.D3D12;
            r.Listening();

            r.Output("*** ERROR: GStreamer gst_parse_launch failed to create video pipeline 1");

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(ReceiverMessageId.VideoFailed, r.Controller.LastError);
        }

        [TestMethod]
        public void VideoErrorWhileRecording_SavesBeforeRestart()
        {
            var r = new ReceiverRig().RecordingConnected();

            r.Output("GStreamer error (video): d3d12videosink_h264 lost device");

            Assert.AreEqual(1, r.Recording.SaveCalls.Count);
            Assert.AreEqual("rec", r.Engine.ValueOf("-mp4"), "録画するはオンのまま起動し直す");
        }

        [TestMethod]
        public void WindowClosedByUser_IsNotAVideoError()
        {
            // 製造前の検証 S5: 映像ウィンドウを × で閉じると、この行のあと接続だけが切れる
            var r = new ReceiverRig().Listening();
            r.Connect();

            r.Output("GStreamer error (video): d3d12videosink_h264 Output window was closed");
            r.Disconnect();

            Assert.AreEqual(ReceiverState.Listening, r.State);
            Assert.AreEqual(1, r.Engines.Count);
            Assert.AreEqual(0, r.Messages.Count);
        }

        // ------------------------------------------------ 表にない組み合わせは無視してログに残す

        [TestMethod]
        public void StopWhileStarting_IsIgnored()
        {
            var r = new ReceiverRig();
            r.Start();

            r.Run(r.Controller.StopAsync());

            Assert.AreEqual(ReceiverState.Starting, r.State);
            Assert.AreEqual(0, r.Engine.StopCalls);
            Assert.IsTrue(r.Logs.Any(l => l.Contains("無視: 停止")));
        }

        [DataTestMethod]
        [DataRow(ReceiverState.Starting)]
        [DataRow(ReceiverState.Listening)]
        [DataRow(ReceiverState.Connected)]
        public void StartWhileRunning_IsIgnored(ReceiverState state)
        {
            var r = new ReceiverRig();
            r.Start();
            if (state != ReceiverState.Starting) r.Listen();
            if (state == ReceiverState.Connected) r.Connect();

            r.Start();

            Assert.AreEqual(state, r.State);
            Assert.AreEqual(1, r.Engines.Count);
        }

        [TestMethod]
        public void ConnectBeforeListening_IsIgnored()
        {
            var r = new ReceiverRig();
            r.Start();

            r.Connect();

            Assert.AreEqual(ReceiverState.Starting, r.State);
        }

        [TestMethod]
        public void EventsFromStoppedEngine_AreIgnored()
        {
            var r = new ReceiverRig().Listening();
            var oldEngine = r.Engine;
            var oldMonitor = r.Monitor;
            r.Run(r.Controller.StopAsync());

            // 止めたあとに遅れて届いたイベント
            oldMonitor.Raise(ConnectionEventKind.Connected);
            oldEngine.Emit("GStreamer error (video): d3d12videosink_h264 Failed");
            oldEngine.Crash(9);
            r.Scheduler.RunAll();

            Assert.AreEqual(ReceiverState.Stopped, r.State);
            Assert.AreEqual(1, r.Engines.Count);
            Assert.AreEqual(0, r.Messages.Count);
        }

        [TestMethod]
        public void MonitorReadFailure_IsLoggedOnly()
        {
            var r = new ReceiverRig().Listening();

            r.Monitor.Fail();
            r.Scheduler.RunAll();

            Assert.AreEqual(ReceiverState.Listening, r.State);
            Assert.IsTrue(r.Logs.Any(l => l.Contains("接続表を読めなかった")));
        }

        [TestMethod]
        public void InvalidSettings_IsErrorWithoutLaunching()
        {
            var r = new ReceiverRig();
            r.Settings.ReceiverName = "-bad";

            r.Start();

            Assert.AreEqual(ReceiverState.Error, r.State);
            Assert.AreEqual(0, r.Engines.Count);
        }

        [TestMethod]
        public void StateChanges_FollowTheDesignedPath()
        {
            var r = new ReceiverRig();
            r.Run(r.Controller.SetRecordEnabledAsync(true));
            r.Listening();
            r.Connect();
            r.Disconnect();
            r.Run(r.Controller.StopAsync());

            // 「録画する」の切替えでも StateChanged は来るので、最初の Stopped が記録される
            CollectionAssert.AreEqual(new[]
            {
                ReceiverState.Stopped, ReceiverState.Starting, ReceiverState.Listening,
                ReceiverState.Recording, ReceiverState.Listening, ReceiverState.Stopped,
            }, r.States);
        }
    }
}
