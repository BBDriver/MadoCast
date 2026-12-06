using System;
using System.IO;
using MadoCast.Engine;

namespace MadoCast.Views
{
    /// <summary>
    /// 外部設計 8 章のメッセージ 14 件の文言。画面に出す文はここにだけ書く。
    /// 専門用語とエラーコードは画面に出さず、ログにだけ残す。
    /// </summary>
    public static class MessageTexts
    {
        public const string Title = "MadoCast";

        // ---------------------------------------------------------------- エラー（案内文の場所に表示）

        public const string E01FilesMissing = "受信の準備に必要なファイルが見つかりません。MadoCast を入れ直してください。";
        public const string E02PortInUse = "ほかのアプリが通信の入口を使っています。ほかのミラーリングアプリを終了してから、もう一度「開始」を押してください。";
        public const string E03VideoFailed = "このパソコンでは映像を表示できませんでした。グラフィックスのドライバーを更新するか、ログを開発者に送ってください。";
        public const string E04EngineStopped = "受信が止まりました。「開始」でもう一度試してください。何度も起きる場合はログを開発者に送ってください。";
        public const string E05RecordingNotSaved = "録画を保存できませんでした。保存先の空き容量と、設定の「録画の保存先」を確かめてください。";
        public const string E06SettingsReset = "設定を読み込めなかったため、初期値で起動しました。必要なら設定画面で入れ直してください。";

        // ---------------------------------------------------------------- 警告・確認（ダイアログ。ボタン名は動作で書く）

        public const string W01PublicNetwork = "このネットワークは「パブリック」のため、iPhone から見えないことがあります。";
        public const string W01OpenSettings = "設定を開く";
        public const string W01StartAnyway = "このまま開始";

        public const string W02NoNetwork = "ネットワークにつながっていません。iPhone と同じ Wi-Fi に接続してください。";
        public const string W02Close = "閉じる";

        public const string W03StopRecording = "録画中です。ここまでを保存して終了しますか？";
        public const string W03SaveAndStop = "保存して終了";
        public const string W03Cancel = "キャンセル";

        public const string W04AlreadyRunning = "MadoCast はすでに起動しています。";
        public const string W04ShowExisting = "開いている画面を表示";

        public const string W05Unsaved = "変更が保存されていません。";
        public const string W05SaveAndClose = "保存して閉じる";
        public const string W05CloseWithoutSaving = "保存せず閉じる";
        public const string W05Cancel = "キャンセル";

        // ---------------------------------------------------------------- お知らせ（メイン画面の下に 5 秒）

        public const string I01OpenFolder = "フォルダを開く";
        public const string I02SinkSwitched = "このパソコンに合わせて映像の出力方式を切り替えました。";
        public const string I03AppliesNextStart = "設定は次に「開始」したときから反映されます。";

        /// <summary>M-I01。ファイル名だけを出す（フォルダは「フォルダを開く」で見せる）。</summary>
        public static string I01RecordingSaved(string savedPath)
        {
            return "録画を保存しました（" + Path.GetFileName(savedPath ?? "") + "）。";
        }

        /// <summary>ReceiverController が出すメッセージの文言。</summary>
        public static string For(ReceiverMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            switch (message.Id)
            {
                case ReceiverMessageId.FilesMissing: return E01FilesMissing;
                case ReceiverMessageId.PortInUse: return E02PortInUse;
                case ReceiverMessageId.VideoFailed: return E03VideoFailed;
                case ReceiverMessageId.EngineStopped: return E04EngineStopped;
                case ReceiverMessageId.RecordingNotSaved: return E05RecordingNotSaved;
                case ReceiverMessageId.RecordingSaved: return I01RecordingSaved(message.Detail);
                case ReceiverMessageId.SinkSwitched: return I02SinkSwitched;
                default: throw new ArgumentOutOfRangeException(nameof(message), message.Id, null);
            }
        }

        /// <summary>エラーの ID だけから文言を引く（状態「エラー」の表示用）。</summary>
        public static string For(ReceiverMessageId id)
        {
            return For(new ReceiverMessage(id, ""));
        }
    }
}
