using System;
using System.Windows.Input;
using MadoCast.Engine;
using MadoCast.Services;

namespace MadoCast.ViewModels
{
    /// <summary>M-W05 の答え。</summary>
    public enum UnsavedChoice
    {
        Save,
        Discard,
        Cancel,
    }

    /// <summary>
    /// S-02 設定画面（外部設計 5・6 章）。開いたときの設定の写しを編集し、「保存」で初めて呼び出し元に返す。
    /// 入力チェックに引っかかった項目は理由を出し、保存ボタンを押せなくする。
    /// </summary>
    public sealed class SettingsViewModel : ObservableObject
    {
        private readonly AppSettings _original;
        private readonly AppSettings _edit;
        private readonly Func<string, bool> _canWriteFolder;
        private readonly RelayCommand _save;

        private string _receiverNameError;
        private string _fixedPinError;
        private string _recordingFolderError;

        /// <param name="current">いまの設定。この画面では書き換えない。</param>
        /// <param name="canWriteFolder">保存先に書き込めるか（単体テストで差し替える）。</param>
        public SettingsViewModel(AppSettings current, Func<string, bool> canWriteFolder)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            _original = current.Clone();
            _edit = current.Clone();
            _canWriteFolder = canWriteFolder ?? SettingsRules.CanWriteFolder;

            _save = new RelayCommand(Save, () => !HasErrors);
            ResetCommand = new RelayCommand(ResetToDefaults);
            CancelCommand = new RelayCommand(() => RequestClose(false));
            ChooseFolderCommand = new RelayCommand(ChooseFolder);
            OpenLogFolderCommand = new RelayCommand(() => LogFolderRequested?.Invoke(this, EventArgs.Empty));
            Validate();
        }

        /// <summary>「保存」で閉じたら true。画面側が Close する。</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>「ログフォルダを開く」（F-11）。</summary>
        public event EventHandler LogFolderRequested;

        /// <summary>フォルダを選ぶダイアログ。引数は今のフォルダ、戻り値は選んだフォルダ（キャンセルは null）。画面側が差し込む。</summary>
        public Func<string, string> PickFolder { get; set; }

        /// <summary>M-W05 を出す。画面側が差し込む。</summary>
        public Func<UnsavedChoice> AskUnsaved { get; set; }

        /// <summary>保存した設定。CloseRequested(true) のあとに読む。</summary>
        public AppSettings Result { get; private set; }

        // ---------------------------------------------------------------- 接続

        /// <summary>C-01 受信名。</summary>
        public string ReceiverName
        {
            get { return _edit.ReceiverName; }
            set
            {
                if (_edit.ReceiverName == value) return;
                _edit.ReceiverName = value;
                Changed(nameof(ReceiverName));
            }
        }

        public string ReceiverNameError
        {
            get { return _receiverNameError; }
        }

        /// <summary>C-02 PIN の方式。</summary>
        public PinMode PinMode
        {
            get { return _edit.PinMode; }
            set
            {
                if (_edit.PinMode == value) return;
                _edit.PinMode = value;
                Changed(nameof(PinMode), nameof(IsPinNone), nameof(IsPinRandom), nameof(IsPinFixed), nameof(IsFixedPinEnabled));
            }
        }

        public bool IsPinNone
        {
            get { return PinMode == PinMode.None; }
            set { if (value) PinMode = PinMode.None; }
        }

        public bool IsPinRandom
        {
            get { return PinMode == PinMode.Random; }
            set { if (value) PinMode = PinMode.Random; }
        }

        public bool IsPinFixed
        {
            get { return PinMode == PinMode.Fixed; }
            set { if (value) PinMode = PinMode.Fixed; }
        }

        /// <summary>C-03 は C-02 が「固定」のときだけ入力できる。</summary>
        public bool IsFixedPinEnabled
        {
            get { return PinMode == PinMode.Fixed; }
        }

        /// <summary>C-03 固定 PIN。</summary>
        public string FixedPin
        {
            get { return _edit.FixedPin; }
            set
            {
                if (_edit.FixedPin == value) return;
                _edit.FixedPin = value;
                Changed(nameof(FixedPin));
            }
        }

        public string FixedPinError
        {
            get { return _fixedPinError; }
        }

        // ---------------------------------------------------------------- 画質

        /// <summary>C-04 フレームレート。</summary>
        public bool Is60Fps
        {
            get { return _edit.FrameRate == 60; }
            set { if (value) SetFrameRate(60); }
        }

        public bool Is30Fps
        {
            get { return _edit.FrameRate == 30; }
            set { if (value) SetFrameRate(30); }
        }

        /// <summary>C-05 解像度。</summary>
        public bool Is1080
        {
            get { return _edit.Resolution == VideoResolution.FullHd1080; }
            set { if (value) SetResolution(VideoResolution.FullHd1080); }
        }

        public bool Is720
        {
            get { return _edit.Resolution == VideoResolution.Hd720; }
            set { if (value) SetResolution(VideoResolution.Hd720); }
        }

        /// <summary>C-06 H.265。オンのときは「映らなければオフに戻してください」と注記を出す。</summary>
        public bool UseH265
        {
            get { return _edit.UseH265; }
            set
            {
                if (_edit.UseH265 == value) return;
                _edit.UseH265 = value;
                Changed(nameof(UseH265));
            }
        }

        /// <summary>C-07 映像の出力方式。</summary>
        public bool IsSinkAuto
        {
            get { return _edit.VideoSink == VideoSink.Auto; }
            set { if (value) SetSink(VideoSink.Auto); }
        }

        public bool IsSinkD3D12
        {
            get { return _edit.VideoSink == VideoSink.D3D12; }
            set { if (value) SetSink(VideoSink.D3D12); }
        }

        public bool IsSinkD3D11
        {
            get { return _edit.VideoSink == VideoSink.D3D11; }
            set { if (value) SetSink(VideoSink.D3D11); }
        }

        // ---------------------------------------------------------------- 音声と録画

        /// <summary>C-08 音声を鳴らす。</summary>
        public bool AudioEnabled
        {
            get { return _edit.AudioEnabled; }
            set
            {
                if (_edit.AudioEnabled == value) return;
                _edit.AudioEnabled = value;
                Changed(nameof(AudioEnabled));
            }
        }

        /// <summary>C-09 録画の保存先（空は初期値）。</summary>
        public string RecordingFolder
        {
            get { return _edit.RecordingFolder; }
            private set
            {
                if (_edit.RecordingFolder == value) return;
                _edit.RecordingFolder = value;
                Changed(nameof(RecordingFolder), nameof(RecordingFolderText));
            }
        }

        public string RecordingFolderText
        {
            get { return MainViewModel.RecordingFolderText(_edit.RecordingFolder); }
        }

        public string RecordingFolderError
        {
            get { return _recordingFolderError; }
        }

        // ---------------------------------------------------------------- 下端のボタン

        public bool HasErrors
        {
            get { return _receiverNameError != null || _fixedPinError != null || _recordingFolderError != null; }
        }

        /// <summary>開いたときから変えたか。</summary>
        public bool IsDirty
        {
            get { return !SameAs(_original); }
        }

        public ICommand SaveCommand
        {
            get { return _save; }
        }

        public ICommand ResetCommand { get; }

        public ICommand CancelCommand { get; }

        public ICommand ChooseFolderCommand { get; }

        public ICommand OpenLogFolderCommand { get; }

        /// <summary>
        /// 「×」や Esc、「キャンセル」で閉じようとしたとき。未保存なら M-W05 で聞く。閉じてよければ true。
        /// 「保存して閉じる」でも入力に誤りがあれば閉じない（理由は項目の下に出ている）。
        /// </summary>
        public bool ConfirmClose()
        {
            if (Result != null || !IsDirty) return true;
            var choice = AskUnsaved?.Invoke() ?? UnsavedChoice.Cancel;
            switch (choice)
            {
                case UnsavedChoice.Discard:
                    return true;
                case UnsavedChoice.Save:
                    if (HasErrors) return false;
                    Result = _edit.Clone();
                    return true;
                default:
                    return false;
            }
        }

        // ---------------------------------------------------------------- 内部

        private void Save()
        {
            if (HasErrors) return;
            Result = _edit.Clone();
            CloseRequested?.Invoke(this, true);
        }

        private void RequestClose(bool saved)
        {
            CloseRequested?.Invoke(this, saved);
        }

        /// <summary>「初期値に戻す」。保存するまでは反映しない。</summary>
        private void ResetToDefaults()
        {
            var d = new AppSettings();
            _edit.ReceiverName = d.ReceiverName;
            _edit.PinMode = d.PinMode;
            _edit.FixedPin = d.FixedPin;
            _edit.FrameRate = d.FrameRate;
            _edit.Resolution = d.Resolution;
            _edit.UseH265 = d.UseH265;
            _edit.VideoSink = d.VideoSink;
            _edit.AudioEnabled = d.AudioEnabled;
            _edit.RecordingFolder = d.RecordingFolder;
            Changed(null);
        }

        private void ChooseFolder()
        {
            var picked = PickFolder?.Invoke(RecordingManager.ResolveSaveFolder(_edit.RecordingFolder));
            if (picked != null) RecordingFolder = picked;
        }

        private void SetFrameRate(int fps)
        {
            if (_edit.FrameRate == fps) return;
            _edit.FrameRate = fps;
            Changed(nameof(Is60Fps), nameof(Is30Fps));
        }

        private void SetResolution(VideoResolution resolution)
        {
            if (_edit.Resolution == resolution) return;
            _edit.Resolution = resolution;
            Changed(nameof(Is1080), nameof(Is720));
        }

        private void SetSink(VideoSink sink)
        {
            if (_edit.VideoSink == sink) return;
            _edit.VideoSink = sink;
            Changed(nameof(IsSinkAuto), nameof(IsSinkD3D12), nameof(IsSinkD3D11));
        }

        /// <summary>null を渡すとすべての表示を更新する。</summary>
        private void Changed(params string[] names)
        {
            Validate();
            if (names == null)
            {
                OnPropertyChanged(string.Empty);
            }
            else
            {
                OnPropertiesChanged(names);
                OnPropertiesChanged(nameof(ReceiverNameError), nameof(FixedPinError), nameof(RecordingFolderError),
                                    nameof(HasErrors), nameof(IsDirty));
            }
            _save.RaiseCanExecuteChanged();
        }

        private void Validate()
        {
            _receiverNameError = SettingsRules.ReceiverNameError(_edit.ReceiverName);
            _fixedPinError = SettingsRules.FixedPinError(_edit.PinMode, _edit.FixedPin);
            // 保存先は書き込みを試すので、変わったときだけ確かめ直す
            if (_checkedFolder == null || _checkedFolder != (_edit.RecordingFolder ?? ""))
            {
                _checkedFolder = _edit.RecordingFolder ?? "";
                _recordingFolderError = SettingsRules.RecordingFolderError(_edit.RecordingFolder, _canWriteFolder);
            }
        }

        private string _checkedFolder;

        private bool SameAs(AppSettings o)
        {
            return _edit.ReceiverName == o.ReceiverName
                && _edit.PinMode == o.PinMode
                && _edit.FixedPin == o.FixedPin
                && _edit.FrameRate == o.FrameRate
                && _edit.Resolution == o.Resolution
                && _edit.UseH265 == o.UseH265
                && _edit.VideoSink == o.VideoSink
                && _edit.AudioEnabled == o.AudioEnabled
                && (_edit.RecordingFolder ?? "") == (o.RecordingFolder ?? "");
        }
    }
}
