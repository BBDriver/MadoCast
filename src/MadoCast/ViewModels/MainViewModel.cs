using System;
using System.Threading.Tasks;
using System.Windows.Input;
using MadoCast.Engine;
using MadoCast.Services;
using MadoCast.Views;

namespace MadoCast.ViewModels
{
    /// <summary>状態バッジの色（外部設計 3 章「状態の色」）。</summary>
    public enum BadgeKind
    {
        Idle,
        Listening,
        Connected,
        Recording,
        Error,
    }

    /// <summary>
    /// S-01 メイン画面（外部設計 5 章）。ReceiverController の状態を表示に直すだけで、状態は持たない。
    /// 操作は ReceiverController に渡す。
    /// </summary>
    public sealed class MainViewModel : ObservableObject
    {
        /// <summary>お知らせ（M-I）を出しておく時間。</summary>
        public static readonly TimeSpan ToastDuration = TimeSpan.FromSeconds(5);

        private static readonly TimeSpan ElapsedTick = TimeSpan.FromSeconds(1);

        private readonly ReceiverController _controller;
        private readonly Func<AppSettings> _settings;
        private readonly IUiScheduler _scheduler;
        private readonly Func<DateTime> _now;
        private readonly Action<string> _log;
        private readonly RelayCommand _startStop;
        private readonly RelayCommand _toastAction;

        private ReceiverState _lastState;
        private string _activeReceiverName;
        private string _pendingError;
        private IDisposable _elapsedTimer;
        private IDisposable _toastTimer;
        private string _toastText;
        private string _toastActionText;
        private Action _toastActionHandler;

        public MainViewModel(ReceiverController controller, Func<AppSettings> settings, IUiScheduler scheduler,
                             Func<DateTime> now, string version, Action<string> log = null)
        {
            _controller = controller ?? throw new ArgumentNullException(nameof(controller));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
            _now = now ?? (() => DateTime.Now);
            _log = log ?? (_ => { });
            VersionText = "v" + version;
            _lastState = controller.State;
            _activeReceiverName = settings().ReceiverName;

            _startStop = new RelayCommand(OnStartStop, () => CanStartStop);
            _toastAction = new RelayCommand(OnToastAction, () => _toastActionHandler != null);
            OpenSettingsCommand = new RelayCommand(() => SettingsRequested?.Invoke(this, EventArgs.Empty));
            OpenDiagnosticsCommand = new RelayCommand(() => DiagnosticsRequested?.Invoke(this, EventArgs.Empty));

            controller.StateChanged += (s, e) => OnControllerChanged();
            controller.MessageRaised += (s, m) => OnMessage(m);
        }

        /// <summary>歯車ボタン。画面側が S-02 を開く。</summary>
        public event EventHandler SettingsRequested;

        /// <summary>「診断する」「つながらないときは」。画面側が S-03 を開く。</summary>
        public event EventHandler DiagnosticsRequested;

        /// <summary>M-I01 の「フォルダを開く」。引数は保存したファイルのパス。</summary>
        public event EventHandler<string> ShowFileRequested;

        public ReceiverState State
        {
            get { return _controller.State; }
        }

        // ---------------------------------------------------------------- 1 状態バッジ

        public BadgeKind BadgeKind
        {
            get
            {
                switch (State)
                {
                    case ReceiverState.Listening: return BadgeKind.Listening;
                    case ReceiverState.Connected: return BadgeKind.Connected;
                    case ReceiverState.Recording: return BadgeKind.Recording;
                    case ReceiverState.Error: return BadgeKind.Error;
                    default: return BadgeKind.Idle;
                }
            }
        }

        public string BadgeText
        {
            get
            {
                switch (State)
                {
                    case ReceiverState.Stopped: return "停止中";
                    case ReceiverState.Starting: return "準備中";
                    case ReceiverState.Listening: return "受信待ち";
                    case ReceiverState.Connected: return "接続中";
                    case ReceiverState.Recording: return "録画中 " + ElapsedText;
                    default: return "エラー";
                }
            }
        }

        /// <summary>録画中の経過時間（00:12:34）。</summary>
        public string ElapsedText
        {
            get
            {
                var started = _controller.RecordingStartedAt;
                if (started == null) return "";
                var e = _now() - started.Value;
                if (e < TimeSpan.Zero) e = TimeSpan.Zero;
                return string.Format("{0:00}:{1:00}:{2:00}", (int)e.TotalHours, e.Minutes, e.Seconds);
            }
        }

        // ---------------------------------------------------------------- 2 案内文（エラーのときはメッセージ）

        public string GuideText
        {
            get
            {
                if (State == ReceiverState.Error && _controller.LastError != null)
                {
                    return MessageTexts.For(_controller.LastError.Value);
                }
                if (_pendingError != null) return _pendingError;

                switch (State)
                {
                    case ReceiverState.Stopped:
                        return "「開始」を押すと iPhone からこのパソコンを選べるようになります";
                    case ReceiverState.Starting:
                        return "準備しています…";
                    case ReceiverState.Listening:
                        return "iPhone の「画面ミラーリング」で「" + _activeReceiverName + "」を選んでください";
                    case ReceiverState.Connected:
                        return "映しています。全画面は映像を選んで Alt+Enter";
                    case ReceiverState.Recording:
                        return "録画しています。切断すると保存します（保存先: " + RecordingFolderText(_settings().RecordingFolder) + "）";
                    default:
                        return MessageTexts.E04EngineStopped;
                }
            }
        }

        /// <summary>案内文の場所にエラーを出しているか。「診断する」ボタンを添える（外部設計 8 章）。</summary>
        public bool IsShowingError
        {
            get { return (State == ReceiverState.Error && _controller.LastError != null) || _pendingError != null; }
        }

        // ---------------------------------------------------------------- 3 開始/停止

        public string StartStopText
        {
            get { return IsStartAction ? "▶ 開始" : "■ 停止"; }
        }

        /// <summary>停止中とエラーは「開始」（アクセント色）。</summary>
        public bool IsStartAction
        {
            get { return State == ReceiverState.Stopped || State == ReceiverState.Error; }
        }

        public bool CanStartStop
        {
            get { return !_controller.IsBusy && State != ReceiverState.Starting; }
        }

        public ICommand StartStopCommand
        {
            get { return _startStop; }
        }

        // ---------------------------------------------------------------- 4 受信名・5 PIN

        public string ReceiverName
        {
            get { return _settings().ReceiverName; }
        }

        /// <summary>受信待ちの間だけ 4 桁を大きく出す。</summary>
        public bool IsPinLarge
        {
            get { return State == ReceiverState.Listening && _controller.DisplayPin != null; }
        }

        /// <summary>PIN の見出し。大きく出している間は入力先を添える（画面図どおり）。</summary>
        public string PinLabel
        {
            get { return IsPinLarge ? "PIN（iPhone に入力）" : "PIN"; }
        }

        public string PinText
        {
            get
            {
                if (IsPinLarge) return _controller.DisplayPin;
                return _settings().PinMode == PinMode.None ? "なし" : "受信待ちの間に表示します";
            }
        }

        // ---------------------------------------------------------------- 6 録画する

        public bool RecordEnabled
        {
            get { return _controller.RecordEnabled; }
            set
            {
                if (value == _controller.RecordEnabled) return;
                _pendingError = null;
                Run("録画の切替え", () => _controller.SetRecordEnabledAsync(value));
                // 受け付けられなかったときにスイッチを元に戻す
                OnPropertiesChanged(nameof(RecordEnabled), nameof(GuideText), nameof(IsShowingError));
            }
        }

        public bool CanToggleRecording
        {
            get { return _controller.CanToggleRecording; }
        }

        public ICommand OpenSettingsCommand { get; }

        public ICommand OpenDiagnosticsCommand { get; }

        // ---------------------------------------------------------------- 7 版数・お知らせ

        public string VersionText { get; }

        public string ToastText
        {
            get { return _toastText; }
            private set
            {
                if (Set(ref _toastText, value)) OnPropertyChanged(nameof(IsToastVisible));
            }
        }

        public bool IsToastVisible
        {
            get { return _toastText != null; }
        }

        public string ToastActionText
        {
            get { return _toastActionText; }
            private set
            {
                if (Set(ref _toastActionText, value)) OnPropertyChanged(nameof(HasToastAction));
            }
        }

        public bool HasToastAction
        {
            get { return _toastActionText != null; }
        }

        public ICommand ToastActionCommand
        {
            get { return _toastAction; }
        }

        /// <summary>お知らせを 5 秒出す。前のお知らせは置き換える。M-I03 は設定画面から呼ぶ。</summary>
        public void ShowToast(string text, string actionText = null, Action action = null)
        {
            _toastTimer?.Dispose();
            ToastText = text;
            ToastActionText = actionText;
            _toastActionHandler = action;
            _toastAction.RaiseCanExecuteChanged();
            _toastTimer = _scheduler.Schedule(ToastDuration, HideToast);
        }

        public void HideToast()
        {
            _toastTimer?.Dispose();
            _toastTimer = null;
            ToastText = null;
            ToastActionText = null;
            _toastActionHandler = null;
            _toastAction.RaiseCanExecuteChanged();
        }

        /// <summary>設定画面で保存したあとに呼ぶ（受信名・PIN の表示を変える）。</summary>
        public void RefreshSettings()
        {
            if (State == ReceiverState.Stopped || State == ReceiverState.Error)
            {
                _activeReceiverName = _settings().ReceiverName;
            }
            OnPropertiesChanged(nameof(ReceiverName), nameof(PinText), nameof(PinLabel), nameof(IsPinLarge), nameof(GuideText));
        }

        /// <summary>
        /// 設定画面で保存したあとに呼ぶ。受信を止めずに保存したときは、次の開始から反映されることを知らせる（M-I03）。
        /// </summary>
        public void OnSettingsSaved()
        {
            RefreshSettings();
            if (State != ReceiverState.Stopped && State != ReceiverState.Error)
            {
                ShowToast(MessageTexts.I03AppliesNextStart);
            }
        }

        /// <summary>
        /// 受信と関係のないエラーを案内文の場所に出す（M-E06 設定を読み込めなかった）。
        /// 「開始」を押すか、受信が進むと消える。
        /// </summary>
        public void ShowError(string text)
        {
            _pendingError = text;
            Refresh();
        }

        /// <summary>メイン画面の「×」。録画中なら M-W03。閉じてよければ true。</summary>
        public Task<bool> CloseAsync()
        {
            return _controller.ShutdownAsync();
        }

        /// <summary>保存先の表示。初期値（空）は「ビデオ\MadoCast」と書く。</summary>
        public static string RecordingFolderText(string setting)
        {
            return string.IsNullOrWhiteSpace(setting) ? @"ビデオ\MadoCast" : setting;
        }

        // ---------------------------------------------------------------- 内部

        private void OnStartStop()
        {
            _pendingError = null;
            if (IsStartAction)
            {
                Run("開始", _controller.StartAsync);
            }
            else
            {
                Run("停止", _controller.StopAsync);
            }
            Refresh();
        }

        private void OnToastAction()
        {
            var handler = _toastActionHandler;
            HideToast();
            handler?.Invoke();
        }

        private void OnControllerChanged()
        {
            var state = State;
            if (state != _lastState)
            {
                if (state == ReceiverState.Starting && (_lastState == ReceiverState.Stopped || _lastState == ReceiverState.Error))
                {
                    // 案内文の受信名は、uxplay.exe に渡した名前に合わせる
                    _activeReceiverName = _settings().ReceiverName;
                }
                if (state == ReceiverState.Starting || state == ReceiverState.Connected || state == ReceiverState.Recording)
                {
                    _pendingError = null;
                }
                _lastState = state;
            }
            UpdateElapsedTimer();
            Refresh();
        }

        private void OnMessage(ReceiverMessage message)
        {
            switch (message.Id)
            {
                case ReceiverMessageId.RecordingSaved:
                    var path = message.Detail;
                    ShowToast(MessageTexts.For(message), MessageTexts.I01OpenFolder, () => ShowFileRequested?.Invoke(this, path));
                    break;
                case ReceiverMessageId.SinkSwitched:
                    ShowToast(MessageTexts.For(message));
                    break;
                default:
                    // 状態「エラー」は LastError で出す。受信を続けたままのエラー（録画の保存失敗）はここで覚えて出す
                    if (message.IsError) _pendingError = MessageTexts.For(message);
                    break;
            }
            Refresh();
        }

        private void UpdateElapsedTimer()
        {
            if (State == ReceiverState.Recording)
            {
                if (_elapsedTimer == null) _elapsedTimer = _scheduler.Schedule(ElapsedTick, OnElapsedTick);
            }
            else if (_elapsedTimer != null)
            {
                _elapsedTimer.Dispose();
                _elapsedTimer = null;
            }
        }

        private void OnElapsedTick()
        {
            _elapsedTimer = null;
            UpdateElapsedTimer();
            OnPropertiesChanged(nameof(ElapsedText), nameof(BadgeText));
        }

        private void Refresh()
        {
            OnPropertiesChanged(
                nameof(State), nameof(BadgeKind), nameof(BadgeText), nameof(ElapsedText),
                nameof(GuideText), nameof(IsShowingError),
                nameof(StartStopText), nameof(IsStartAction), nameof(CanStartStop),
                nameof(IsPinLarge), nameof(PinLabel), nameof(PinText),
                nameof(RecordEnabled), nameof(CanToggleRecording));
            _startStop.RaiseCanExecuteChanged();
        }

        private async void Run(string what, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                // ReceiverController は想定した失敗を状態とメッセージで返す。ここに来るのは想定外の例外だけ
                _log(what + "で想定外の例外: " + ex);
            }
            finally
            {
                Refresh();
            }
        }
    }
}
