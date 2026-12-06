using System;
using System.Threading.Tasks;

namespace MadoCast.Engine
{
    /// <summary>受信の状態（外部設計 4 章の 6 状態）。</summary>
    public enum ReceiverState
    {
        Stopped,
        Starting,
        Listening,
        Connected,
        Recording,
        Error,
    }

    /// <summary>ReceiverController が出すメッセージ（外部設計 8 章）。M-W は IUserPrompts、M-E06・M-I03 は画面側が出す。</summary>
    public enum ReceiverMessageId
    {
        /// <summary>M-E01 uxplay.exe や同梱ファイルが見つからない。</summary>
        FilesMissing,

        /// <summary>M-E02 受信に使うポートが使用中。</summary>
        PortInUse,

        /// <summary>M-E03 d3d12・d3d11 とも映像を出せない。</summary>
        VideoFailed,

        /// <summary>M-E04 受信中に uxplay.exe が異常終了。</summary>
        EngineStopped,

        /// <summary>M-E05 録画を保存できない。</summary>
        RecordingNotSaved,

        /// <summary>M-I01 録画を保存した。Detail は保存したファイルのパス。</summary>
        RecordingSaved,

        /// <summary>M-I02 自動で d3d11 に切り替えた。</summary>
        SinkSwitched,
    }

    public sealed class ReceiverMessage : EventArgs
    {
        public ReceiverMessage(ReceiverMessageId id, string detail)
        {
            Id = id;
            Detail = detail ?? "";
        }

        public ReceiverMessageId Id { get; }

        /// <summary>M-I01 のファイルのパスなど。エラーのときはログ向けの補足。</summary>
        public string Detail { get; }

        /// <summary>エラー（M-E）か。エラーは状態「エラー」と一緒に出るとは限らない（録画の保存失敗は受信を続ける）。</summary>
        public bool IsError
        {
            get { return Id <= ReceiverMessageId.RecordingNotSaved; }
        }
    }

    public enum NetworkStatus
    {
        /// <summary>Wi-Fi・有線 LAN とも使えない（M-W02）。</summary>
        Disconnected,

        /// <summary>つながっているネットワークにパブリックが含まれる（M-W01）。</summary>
        Public,

        /// <summary>すべてプライベート（またはドメイン）。</summary>
        Private,
    }

    /// <summary>「開始」時のネットワーク確認。</summary>
    public interface INetworkStatus
    {
        NetworkStatus Check();
    }

    /// <summary>d3d12 が使えるか（内部設計 5 章「自動」の切替え 1）。</summary>
    public interface IGraphicsSupport
    {
        bool IsD3D12Available();
    }

    /// <summary>警告・確認のダイアログ（M-W01〜M-W03）。画面側が実装する。</summary>
    public interface IUserPrompts
    {
        /// <summary>M-W02。閉じるだけ。</summary>
        void ShowNoNetwork();

        /// <summary>M-W01。「このまま開始」なら true。「設定を開く」は画面側で Windows の設定を開いて false。</summary>
        Task<bool> ConfirmPublicNetworkAsync();

        /// <summary>M-W03。「保存して終了」なら true。</summary>
        Task<bool> ConfirmStopRecordingAsync();
    }

    /// <summary>
    /// UI スレッドへの受け渡しとタイマー。アプリでは Dispatcher、単体テストでは手で回す偽物を使う。
    /// ReceiverController の処理はすべてここを通って 1 本のスレッドで順に動く（内部設計 5 章「スレッド」）。
    /// </summary>
    public interface IUiScheduler
    {
        void Post(Action action);

        /// <summary>delay 後に UI スレッドで action を呼ぶ。Dispose で取り消す。</summary>
        IDisposable Schedule(TimeSpan delay, Action action);
    }

    /// <summary>接続の監視（ConnectionMonitor）。単体テストでは偽物に差し替える。</summary>
    public interface IConnectionMonitor : IDisposable
    {
        event EventHandler<ConnectionEvent> Changed;
        event EventHandler<Exception> Failed;
        void Start();
    }
}
