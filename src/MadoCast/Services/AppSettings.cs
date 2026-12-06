namespace MadoCast.Services
{
    /// <summary>C-02 PIN の方式。</summary>
    public enum PinMode
    {
        None,
        Random,
        Fixed,
    }

    /// <summary>C-05 解像度。</summary>
    public enum VideoResolution
    {
        FullHd1080,
        Hd720,
    }

    /// <summary>C-07 映像の出力方式。Auto は起動前に D3D12 か D3D11 に決める（内部設計 5 章）。</summary>
    public enum VideoSink
    {
        Auto,
        D3D12,
        D3D11,
    }

    /// <summary>
    /// 設定 9 項目（外部設計 6 章）とウィンドウ位置。初期値は「何も触らずに一番つながりやすい」組み合わせ。
    /// settings.json との読み書きは SettingsStore が受け持つ。
    /// </summary>
    public sealed class AppSettings
    {
        public const string DefaultReceiverName = "MadoCast";
        public const string DefaultFixedPin = "1234";

        /// <summary>C-01 受信名。</summary>
        public string ReceiverName { get; set; } = DefaultReceiverName;

        /// <summary>C-02 PIN の方式。</summary>
        public PinMode PinMode { get; set; } = PinMode.None;

        /// <summary>C-03 固定 PIN（数字 4 桁）。PinMode が Fixed のときだけ使う。</summary>
        public string FixedPin { get; set; } = DefaultFixedPin;

        /// <summary>C-04 フレームレート（60 か 30）。</summary>
        public int FrameRate { get; set; } = 60;

        /// <summary>C-05 解像度。</summary>
        public VideoResolution Resolution { get; set; } = VideoResolution.FullHd1080;

        /// <summary>C-06 H.265 を使う。</summary>
        public bool UseH265 { get; set; }

        /// <summary>C-07 映像の出力方式。</summary>
        public VideoSink VideoSink { get; set; } = VideoSink.Auto;

        /// <summary>C-08 音声を鳴らす。</summary>
        public bool AudioEnabled { get; set; } = true;

        /// <summary>C-09 録画の保存先。空なら「ビデオ\MadoCast」。</summary>
        public string RecordingFolder { get; set; } = "";

        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }
    }
}
