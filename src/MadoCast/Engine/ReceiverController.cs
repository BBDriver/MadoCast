using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MadoCast.Services;

namespace MadoCast.Engine
{
    /// <summary>ReceiverController が使う部品。OS と画面に触れるものはすべてここから差し替える。</summary>
    public sealed class ReceiverDependencies
    {
        public EnginePaths Paths { get; set; }

        /// <summary>「開始」時点の設定（保存済みのもの）。</summary>
        public Func<AppSettings> Settings { get; set; }

        public Func<IEngineProcess> CreateEngine { get; set; }
        public Func<int, IConnectionMonitor> CreateMonitor { get; set; }
        public INetTables NetTables { get; set; }
        public INetworkStatus Network { get; set; }
        public IGraphicsSupport Graphics { get; set; }
        public IRecordingManager Recording { get; set; }
        public OutputClassifier Classifier { get; set; }
        public IUserPrompts Prompts { get; set; }
        public IUiScheduler Scheduler { get; set; }

        /// <summary>ローカル時刻（録画のファイル名に使う）。</summary>
        public Func<DateTime> Now { get; set; } = () => DateTime.Now;

        /// <summary>「毎回ランダム」の PIN を作る。</summary>
        public Func<string> NewSessionPin { get; set; }

        /// <summary>uxplay.exe に渡す環境変数の SystemRoot。</summary>
        public string SystemRoot { get; set; } = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";

        /// <summary>ログ（区分, 本文）。AppLog につなぐ。</summary>
        public Action<string, string> Log { get; set; } = (category, text) => { };
    }

    /// <summary>
    /// 受信の状態遷移（内部設計 5 章）の唯一の持ち主。画面からの操作と、uxplay.exe・接続監視・タイマーのイベントを
    /// UI スレッド上で 1 つずつ処理し、状態を変えて知らせる。状態を書き換えるのはこのクラスだけ。
    /// </summary>
    public sealed class ReceiverController
    {
        /// <summary>待ち受けまでの待ち時間（初回は GStreamer の準備で 15 秒ほどかかる。内部設計 4 章）。</summary>
        public static readonly TimeSpan ListenTimeout = TimeSpan.FromSeconds(30);

        private const int RecentOutputLines = 40;

        private readonly ReceiverDependencies _d;
        private readonly Queue<string> _recentOutput = new Queue<string>();

        // 起動 1 回ごとに増やし、古い uxplay.exe から遅れて届いたイベントを捨てる
        private int _generation;
        private IEngineProcess _engine;
        private IConnectionMonitor _monitor;
        private IDisposable _listenTimer;
        private VideoSink _currentSink;
        private bool _autoSink;
        private bool _recordingThisRun;
        private DateTime _connectionStarted;
        private ReceiverMessageId? _startupFailure;
        private bool _sinkSwitchPending;

        // 自動の切替えで d3d11 に落としたことを、このセッションの間だけ覚える（settings.json には書かない）
        private bool _forceD3D11ThisSession;

        public ReceiverController(ReceiverDependencies dependencies)
        {
            _d = dependencies ?? throw new ArgumentNullException(nameof(dependencies));
            if (_d.Paths == null || _d.Settings == null || _d.CreateEngine == null || _d.CreateMonitor == null
                || _d.NetTables == null || _d.Network == null || _d.Graphics == null || _d.Recording == null
                || _d.Classifier == null || _d.Prompts == null || _d.Scheduler == null || _d.NewSessionPin == null)
            {
                throw new ArgumentException("ReceiverDependencies に足りない部品があります。", nameof(dependencies));
            }
        }

        public event EventHandler StateChanged;
        public event EventHandler<ReceiverMessage> MessageRaised;

        public ReceiverState State { get; private set; } = ReceiverState.Stopped;

        /// <summary>確認ダイアログの待ちや uxplay.exe の停止中。画面はボタンを押せなくする。</summary>
        public bool IsBusy { get; private set; }

        /// <summary>「録画する」。停止中・エラー・受信待ちの間だけ変えられる。起動のたびにオフから始める。</summary>
        public bool RecordEnabled { get; private set; }

        public bool CanToggleRecording
        {
            get { return !IsBusy && (State == ReceiverState.Stopped || State == ReceiverState.Error || State == ReceiverState.Listening); }
        }

        /// <summary>受信待ちの間に表示する PIN。PIN なしなら null。</summary>
        public string DisplayPin { get; private set; }

        /// <summary>録画中の経過時間の起点（ローカル時刻）。</summary>
        public DateTime? RecordingStartedAt
        {
            get { return State == ReceiverState.Recording ? _connectionStarted : (DateTime?)null; }
        }

        /// <summary>エラー状態のときのメッセージ。</summary>
        public ReceiverMessageId? LastError { get; private set; }

        /// <summary>今動いている uxplay.exe の PID（接続診断の D-06 で「自分の uxplay.exe」を見分ける）。動いていなければ null。</summary>
        public int? EngineProcessId
        {
            get { return _engine != null && !_engine.HasExited ? _engine.ProcessId : (int?)null; }
        }

        /// <summary>今動いている uxplay.exe の出力方式（ログ・診断用）。</summary>
        public VideoSink CurrentSink
        {
            get { return _currentSink; }
        }

        // ---------------------------------------------------------------- 画面からの操作

        /// <summary>開始ボタン（停止中 / エラー）。</summary>
        public async Task StartAsync()
        {
            if (IsBusy || (State != ReceiverState.Stopped && State != ReceiverState.Error))
            {
                Ignore("開始", State);
                return;
            }

            SetBusy(true);
            try
            {
                switch (_d.Network.Check())
                {
                    case NetworkStatus.Disconnected:
                        _d.Log("Receiver", "ネットワーク未接続のため開始しない（M-W02）");
                        _d.Prompts.ShowNoNetwork();
                        return;
                    case NetworkStatus.Public:
                        if (!await _d.Prompts.ConfirmPublicNetworkAsync())
                        {
                            _d.Log("Receiver", "パブリックのため開始を取りやめた（M-W01）");
                            return;
                        }
                        break;
                }
                Launch();
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>停止ボタン（受信待ち / 接続中 / 録画中）。起動中は押せない。</summary>
        public async Task StopAsync()
        {
            if (IsBusy || !(State == ReceiverState.Listening || State == ReceiverState.Connected || State == ReceiverState.Recording))
            {
                Ignore("停止", State);
                return;
            }

            SetBusy(true);
            try
            {
                var wasRecording = State == ReceiverState.Recording;
                if (wasRecording && !await _d.Prompts.ConfirmStopRecordingAsync())
                {
                    return;
                }
                var result = await StopEngineAsync();
                if (wasRecording)
                {
                    SaveRecording(result == StopResult.Killed);
                }
                DisplayPin = null;
                SetState(ReceiverState.Stopped);
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>「録画する」の切替え。受信待ちなら uxplay.exe を -mp4 あり／なしで起動し直す。</summary>
        public async Task SetRecordEnabledAsync(bool enabled)
        {
            if (enabled == RecordEnabled) return;
            if (!CanToggleRecording)
            {
                Ignore("録画の切替え", State);
                return;
            }

            RecordEnabled = enabled;
            _d.Log("Receiver", "録画する: " + (enabled ? "オン" : "オフ"));
            if (State != ReceiverState.Listening)
            {
                RaiseStateChanged();
                return;
            }

            // 接続前なので iPhone 側の操作は要らない
            SetBusy(true);
            try
            {
                await StopEngineAsync();
                Launch();
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>
        /// メイン画面の「×」。録画中なら M-W03 で確かめ、受信を止めてから true を返す。キャンセルされたら false（閉じない）。
        /// </summary>
        public async Task<bool> ShutdownAsync()
        {
            if (State == ReceiverState.Recording && !IsBusy && !await _d.Prompts.ConfirmStopRecordingAsync())
            {
                return false;
            }

            SetBusy(true);
            try
            {
                var wasRecording = State == ReceiverState.Recording;
                if (_engine != null)
                {
                    var result = await StopEngineAsync();
                    if (wasRecording)
                    {
                        SaveRecording(result == StopResult.Killed);
                    }
                }
                DisplayPin = null;
                SetState(ReceiverState.Stopped);
                return true;
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------------------------------------------------------------- 起動と停止

        /// <summary>ポート点検 → 出力方式を決める → uxplay.exe を起動して「起動中」へ。</summary>
        private void Launch()
        {
            var settings = _d.Settings().Clone();
            LastError = null;
            _startupFailure = null;
            _recentOutput.Clear();

            // uxplay.exe はポートが使用中でもエラーを出さずに起動するので、先に調べる（M-E02）
            IReadOnlyList<PortConflict> conflicts;
            try
            {
                conflicts = PortChecker.FindConflicts(_d.NetTables.GetTcpEntries(), _d.NetTables.GetUdpEntries(), null);
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                _d.Log("Receiver", "ポートを点検できなかった（そのまま起動する）: " + ex.Message);
                conflicts = new PortConflict[0];
            }
            if (conflicts.Count > 0)
            {
                EnterError(ReceiverMessageId.PortInUse, string.Join(", ", conflicts.Select(c => c.ToString())));
                return;
            }

            _autoSink = settings.VideoSink == VideoSink.Auto;
            var sink = ChooseSink(settings.VideoSink);

            if (RecordEnabled)
            {
                var rescued = _d.Recording.RescueLeftovers();
                LogSave("前回の残りの録画", rescued);
            }

            var sessionPin = settings.PinMode == PinMode.Random ? _d.NewSessionPin() : null;
            string[] args;
            try
            {
                args = EngineArguments.Build(settings, sink, RecordEnabled, _d.Paths.RcFile, sessionPin);
            }
            catch (ArgumentException ex)
            {
                // 画面の入力チェックを通らない値（settings.json の手書きなど）
                EnterError(ReceiverMessageId.EngineStopped, "設定から起動引数を作れない: " + ex.Message);
                return;
            }

            var generation = ++_generation;
            var engine = _d.CreateEngine();
            engine.OutputReceived += (s, e) => _d.Scheduler.Post(() => OnOutput(generation, e));
            engine.Exited += (s, e) => _d.Scheduler.Post(() => OnExited(generation, e));

            try
            {
                Directory.CreateDirectory(_d.Paths.WorkDirectory);
                engine.Start(_d.Paths.UxplayExe, args, _d.Paths.WorkDirectory, _d.Paths.BuildEnvironment(_d.SystemRoot));
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is UnauthorizedAccessException)
            {
                engine.Dispose();
                EnterError(ReceiverMessageId.FilesMissing, "uxplay.exe を起動できない: " + ex.Message);
                return;
            }

            _engine = engine;
            _currentSink = sink;
            _recordingThisRun = RecordEnabled;
            DisplayPin = EngineArguments.DisplayPin(settings, sessionPin);
            _d.Log("Engine", "起動 PID=" + engine.ProcessId + " 引数: " + CommandLine.Join(MaskPin(args)));

            var monitor = _d.CreateMonitor(engine.ProcessId);
            monitor.Changed += (s, e) => _d.Scheduler.Post(() => OnConnection(generation, e));
            monitor.Failed += (s, e) => _d.Log("Monitor", "接続表を読めなかった: " + e.Message);
            _monitor = monitor;
            monitor.Start();

            _listenTimer = _d.Scheduler.Schedule(ListenTimeout, () => OnListenTimeout(generation));
            SetState(ReceiverState.Starting);
        }

        private VideoSink ChooseSink(VideoSink setting)
        {
            if (setting != VideoSink.Auto) return setting;
            if (_forceD3D11ThisSession) return VideoSink.D3D11;
            if (_d.Graphics.IsD3D12Available()) return VideoSink.D3D12;

            // 最初から d3d11 で起動して知らせる（内部設計 5 章「自動」の切替え 1）
            _d.Log("Receiver", "d3d12 が使えないため d3d11 で起動する");
            Raise(ReceiverMessageId.SinkSwitched, "");
            return VideoSink.D3D11;
        }

        /// <summary>uxplay.exe を止めて片付ける。止まるまでのあいだに届くイベントは捨てる。</summary>
        private async Task<StopResult> StopEngineAsync()
        {
            var engine = _engine;
            ReleaseWatchers();
            if (engine == null) return StopResult.AlreadyExited;

            // 以後この uxplay.exe から届くイベントは古いものとして捨てる
            _generation++;
            _engine = null;
            StopResult result;
            try
            {
                result = await engine.StopAsync(EngineProcess.DefaultStopTimeout);
            }
            finally
            {
                engine.Dispose();
            }
            _d.Log("Engine", "停止: " + result);
            return result;
        }

        private void ReleaseWatchers()
        {
            _listenTimer?.Dispose();
            _listenTimer = null;
            _monitor?.Dispose();
            _monitor = null;
        }

        // ---------------------------------------------------------------- イベント（UI スレッド上）

        private void OnOutput(int generation, EngineOutputEventArgs e)
        {
            _d.Log("uxplay", e.Line);
            if (generation != _generation) return;

            _recentOutput.Enqueue(e.Line);
            while (_recentOutput.Count > RecentOutputLines) _recentOutput.Dequeue();

            var match = _d.Classifier.Classify(e.Line);
            switch (match.Kind)
            {
                case OutputKind.VideoOutputFailed:
                    _ = Guard(OnVideoFailedAsync(match.RuleId));
                    break;
                case OutputKind.RecordingFailed:
                    // uxplay.exe はこのあとすぐ終わる。終了の処理で M-E05 にする
                    _startupFailure = ReceiverMessageId.RecordingNotSaved;
                    break;
                case OutputKind.EngineFilesMissing:
                    _startupFailure = ReceiverMessageId.FilesMissing;
                    break;
            }
        }

        /// <summary>
        /// 映像を出せない。自動で d3d12 なら d3d11 で起動し直して M-I02、そうでなければ M-E03。
        /// uxplay.exe は映像のエラーでは終了しないことがあるため、出力の行で判断する（内部設計 5 章）。
        /// </summary>
        private async Task OnVideoFailedAsync(string ruleId)
        {
            if (IsBusy || _engine == null) return;

            SetBusy(true);
            try
            {
                var wasRecording = State == ReceiverState.Recording;
                var result = await StopEngineAsync();
                if (wasRecording)
                {
                    SaveRecording(result == StopResult.Killed);
                }

                if (_autoSink && _currentSink == VideoSink.D3D12)
                {
                    _d.Log("Receiver", "d3d12 で映像を出せない（" + ruleId + "）ため d3d11 で起動し直す");
                    _forceD3D11ThisSession = true;
                    _sinkSwitchPending = true;
                    Launch();
                }
                else
                {
                    EnterError(ReceiverMessageId.VideoFailed, ruleId + " / " + _currentSink);
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void OnConnection(int generation, ConnectionEvent e)
        {
            if (generation != _generation) return;

            switch (e.Kind)
            {
                case ConnectionEventKind.ListeningStarted:
                    if (State != ReceiverState.Starting) return;
                    _listenTimer?.Dispose();
                    _listenTimer = null;
                    SetState(ReceiverState.Listening);
                    if (_sinkSwitchPending)
                    {
                        _sinkSwitchPending = false;
                        Raise(ReceiverMessageId.SinkSwitched, "");
                    }
                    break;

                case ConnectionEventKind.Connected:
                    if (State != ReceiverState.Listening)
                    {
                        Ignore("接続", State);
                        return;
                    }
                    _d.Log("Receiver", "接続: " + e.Peer);
                    if (_recordingThisRun)
                    {
                        _connectionStarted = _d.Now();
                        SetState(ReceiverState.Recording);
                    }
                    else
                    {
                        SetState(ReceiverState.Connected);
                    }
                    break;

                case ConnectionEventKind.Disconnected:
                    if (State != ReceiverState.Connected && State != ReceiverState.Recording)
                    {
                        Ignore("切断", State);
                        return;
                    }
                    _d.Log("Receiver", "切断: " + e.Peer);
                    var wasRecording = State == ReceiverState.Recording;
                    SetState(ReceiverState.Listening);
                    if (wasRecording)
                    {
                        SaveRecording(false);
                    }
                    break;
            }
        }

        /// <summary>MadoCast が止めていないのに uxplay.exe が終わった。</summary>
        private void OnExited(int generation, EngineExitedEventArgs e)
        {
            if (generation != _generation || e.StopRequested) return;

            _d.Log("Engine", "異常終了 コード=" + e.ExitCode);
            var engine = _engine;
            _engine = null;
            _generation++;
            ReleaseWatchers();
            engine?.Dispose();

            var wasRecording = State == ReceiverState.Recording;
            var wasStarting = State == ReceiverState.Starting;
            if (wasRecording)
            {
                SaveRecording(false);
            }

            // 起動中なら出力から理由を決める（M-E01・M-E05 など）。受信中なら M-E04
            var id = wasStarting && _startupFailure.HasValue ? _startupFailure.Value : ReceiverMessageId.EngineStopped;
            EnterError(id, "終了コード " + e.ExitCode + Environment.NewLine + string.Join(Environment.NewLine, _recentOutput));
        }

        private void OnListenTimeout(int generation)
        {
            if (generation != _generation || State != ReceiverState.Starting || IsBusy) return;
            _ = Guard(FailStartupAsync());
        }

        private async Task FailStartupAsync()
        {
            SetBusy(true);
            try
            {
                _d.Log("Receiver", ListenTimeout.TotalSeconds + " 秒たっても待ち受けない");
                await StopEngineAsync();
                EnterError(_startupFailure ?? ReceiverMessageId.EngineStopped,
                    "待ち受けまで進まない" + Environment.NewLine + string.Join(Environment.NewLine, _recentOutput));
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ---------------------------------------------------------------- 録画

        /// <param name="killed">強制終了した。mp4 が壊れている可能性があるので M-E05 にする（内部設計 4 章「止め方」）。</param>
        private void SaveRecording(bool killed)
        {
            var result = _d.Recording.SaveFinished(_connectionStarted);
            LogSave("録画", result);

            if (!result.Succeeded)
            {
                Raise(ReceiverMessageId.RecordingNotSaved, result.Error?.Message);
            }
            else if (killed)
            {
                Raise(ReceiverMessageId.RecordingNotSaved, "強制終了したため録画が壊れている可能性がある");
            }
            else if (result.SavedFiles.Count > 0)
            {
                Raise(ReceiverMessageId.RecordingSaved, result.SavedFiles[result.SavedFiles.Count - 1]);
            }
        }

        private void LogSave(string what, RecordingSaveResult result)
        {
            foreach (var f in result.SavedFiles) _d.Log("Recording", what + "を保存: " + f);
            foreach (var f in result.FailedFiles) _d.Log("Recording", what + "を保存できない: " + f + " " + result.Error?.Message);
        }

        // ---------------------------------------------------------------- 状態と通知

        private void EnterError(ReceiverMessageId id, string detail)
        {
            _d.Log("Receiver", "エラー " + id + ": " + detail);
            DisplayPin = null;
            LastError = id;
            SetState(ReceiverState.Error);
            Raise(id, detail);
        }

        private void SetState(ReceiverState state)
        {
            if (State == state) return;
            _d.Log("Receiver", "状態: " + State + " → " + state);
            State = state;
            if (state != ReceiverState.Error) LastError = null;
            RaiseStateChanged();
        }

        private void SetBusy(bool busy)
        {
            if (IsBusy == busy) return;
            IsBusy = busy;
            RaiseStateChanged();
        }

        private void RaiseStateChanged()
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Raise(ReceiverMessageId id, string detail)
        {
            MessageRaised?.Invoke(this, new ReceiverMessage(id, detail));
        }

        private void Ignore(string what, ReceiverState state)
        {
            // 表にない組み合わせは無視してログにだけ残す（内部設計 5 章）
            _d.Log("Receiver", "無視: " + what + "（状態 " + state + (IsBusy ? "、処理中" : "") + "）");
        }

        private async Task Guard(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                _d.Log("Receiver", "予期しない例外: " + ex);
            }
        }

        /// <summary>ログに固定 PIN を残さない（内部設計 6 章）。</summary>
        private static IEnumerable<string> MaskPin(IReadOnlyList<string> args)
        {
            for (var i = 0; i < args.Count; i++)
            {
                yield return i > 0 && args[i - 1] == "-pin" ? "****" : args[i];
            }
        }
    }
}
