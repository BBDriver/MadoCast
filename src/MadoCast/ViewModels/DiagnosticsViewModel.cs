using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using MadoCast.Services.Diagnostics;

namespace MadoCast.ViewModels
{
    /// <summary>点検 1 行の表示。</summary>
    public enum CheckRowState
    {
        Waiting,
        Running,
        Ok,
        Warning,
        Ng,
    }

    public sealed class DiagnosticRowViewModel : ObservableObject
    {
        private CheckRowState _state = CheckRowState.Waiting;
        private CheckResult _result;
        private bool _isExpanded;

        public DiagnosticRowViewModel(IDiagnosticCheck check, ICommand action)
        {
            Check = check;
            ActionCommand = action;
        }

        public IDiagnosticCheck Check { get; }

        public string Id
        {
            get { return Check.Id; }
        }

        public string Name
        {
            get { return Check.Name; }
        }

        public CheckRowState State
        {
            get { return _state; }
        }

        public CheckResult Result
        {
            get { return _result; }
        }

        /// <summary>「OK」「注意」「NG」。点検前は空、点検中は「点検中…」。</summary>
        public string StatusText
        {
            get
            {
                switch (_state)
                {
                    case CheckRowState.Waiting: return "";
                    case CheckRowState.Running: return "点検中…";
                    default: return _result.StatusText;
                }
            }
        }

        public string Detail
        {
            get { return _result?.Detail ?? ""; }
        }

        public bool HasDetail
        {
            get { return Detail.Length > 0; }
        }

        public string Advice
        {
            get { return _result?.Advice ?? ""; }
        }

        /// <summary>NG と注意の行は開いて対処を読める（外部設計 5 章 S-03）。</summary>
        public bool CanExpand
        {
            get { return _result != null && _result.Status != CheckStatus.Ok && _result.Advice.Length > 0; }
        }

        public bool IsExpanded
        {
            get { return _isExpanded && CanExpand; }
            set { Set(ref _isExpanded, value); }
        }

        /// <summary>D-02 の「設定を開く」。NG のときだけ出す。</summary>
        public bool HasAction
        {
            get { return Check.ActionText != null && _result != null && _result.Status == CheckStatus.Ng; }
        }

        public string ActionText
        {
            get { return Check.ActionText; }
        }

        public ICommand ActionCommand { get; }

        internal void SetRunning()
        {
            _state = CheckRowState.Running;
            _result = null;
            _isExpanded = false;
            OnPropertyChanged(string.Empty);
        }

        internal void SetWaiting()
        {
            _state = CheckRowState.Waiting;
            _result = null;
            _isExpanded = false;
            OnPropertyChanged(string.Empty);
        }

        internal void SetResult(CheckResult result)
        {
            _result = result;
            _state = result.Status == CheckStatus.Ok ? CheckRowState.Ok : result.Status == CheckStatus.Warning ? CheckRowState.Warning : CheckRowState.Ng;
            // NG は最初から開いておく（友達が対処を探さなくて済む）
            _isExpanded = result.Status == CheckStatus.Ng;
            OnPropertyChanged(string.Empty);
        }
    }

    /// <summary>S-03 接続診断画面（外部設計 5・7 章、内部設計 7 章）。開いたら自動で点検を始める。</summary>
    public sealed class DiagnosticsViewModel : ObservableObject
    {
        private readonly DiagnosticsRunner _runner;
        private readonly Func<DiagnosticsContext> _context;
        private readonly Func<DateTime> _now;
        private readonly string _version;
        private readonly int _windowsBuild;
        private readonly string _logDirectory;
        private readonly RelayCommand _rerun;
        private readonly RelayCommand _copy;
        private bool _isRunning;
        private bool _copied;

        public DiagnosticsViewModel(DiagnosticsRunner runner, Func<DiagnosticsContext> context, Func<DateTime> now,
                                    string version, int windowsBuild, string logDirectory)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _now = now ?? (() => DateTime.Now);
            _version = version;
            _windowsBuild = windowsBuild;
            _logDirectory = logDirectory;

            var openNetwork = new RelayCommand(() => NetworkSettingsRequested?.Invoke(this, EventArgs.Empty));
            Rows = new ObservableCollection<DiagnosticRowViewModel>(
                runner.Checks.Select(c => new DiagnosticRowViewModel(c, c.ActionText != null ? openNetwork : null)));

            _rerun = new RelayCommand(() => { var _ = RunAsync(); }, () => !_isRunning);
            _copy = new RelayCommand(Copy, () => !_isRunning);
            OpenLogFolderCommand = new RelayCommand(() => LogFolderRequested?.Invoke(this, EventArgs.Empty));
            CloseCommand = new RelayCommand(() => CloseRequested?.Invoke(this, EventArgs.Empty));
        }

        public event EventHandler NetworkSettingsRequested;
        public event EventHandler LogFolderRequested;
        public event EventHandler CloseRequested;

        /// <summary>クリップボードに入れる。画面側が差し込む。</summary>
        public Action<string> CopyToClipboard { get; set; }

        public ObservableCollection<DiagnosticRowViewModel> Rows { get; }

        public bool IsRunning
        {
            get { return _isRunning; }
        }

        /// <summary>点検のあとのまとめ（「NG が 1 件あります」など）。</summary>
        public string Summary
        {
            get
            {
                if (_isRunning) return "点検しています…";
                if (Rows.Any(r => r.Result == null)) return "";
                var ng = Rows.Count(r => r.State == CheckRowState.Ng);
                var warn = Rows.Count(r => r.State == CheckRowState.Warning);
                if (ng == 0 && warn == 0) return "問題は見つかりませんでした。";
                var parts = new List<string>();
                if (ng > 0) parts.Add("NG が " + ng + " 件");
                if (warn > 0) parts.Add("注意が " + warn + " 件");
                return string.Join("、", parts) + "あります。行を開くと対処を読めます。";
            }
        }

        /// <summary>「コピーしました」を一時的に出す。</summary>
        public bool Copied
        {
            get { return _copied; }
            private set { Set(ref _copied, value); }
        }

        public ICommand RerunCommand
        {
            get { return _rerun; }
        }

        public ICommand CopyCommand
        {
            get { return _copy; }
        }

        public ICommand OpenLogFolderCommand { get; }

        public ICommand CloseCommand { get; }

        /// <summary>点検を上から順に行う。画面を開いたときと「もう一度点検」で呼ぶ。</summary>
        public async Task RunAsync()
        {
            if (_isRunning) return;
            SetRunning(true);
            Copied = false;
            foreach (var row in Rows) row.SetWaiting();
            try
            {
                var context = _context();
                if (Rows.Count > 0) Rows[0].SetRunning();
                await _runner.RunAsync(context, (i, result) =>
                {
                    Rows[i].SetResult(result);
                    if (i + 1 < Rows.Count) Rows[i + 1].SetRunning();
                });
            }
            finally
            {
                SetRunning(false);
            }
        }

        /// <summary>「結果をコピー」の中身。</summary>
        public string BuildReport()
        {
            return DiagnosticsRunner.FormatReport(_version, _windowsBuild, _now(), _runner.Checks,
                                                  Rows.Select(r => r.Result).ToList(), _logDirectory);
        }

        private void Copy()
        {
            CopyToClipboard?.Invoke(BuildReport());
            Copied = true;
        }

        private void SetRunning(bool running)
        {
            _isRunning = running;
            OnPropertiesChanged(nameof(IsRunning), nameof(Summary));
            _rerun.RaiseCanExecuteChanged();
            _copy.RaiseCanExecuteChanged();
        }
    }
}
