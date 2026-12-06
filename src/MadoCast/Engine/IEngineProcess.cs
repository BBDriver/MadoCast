using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MadoCast.Engine
{
    /// <summary>止め方の結果（内部設計 4 章「止め方」）。</summary>
    public enum StopResult
    {
        /// <summary>止める前に終わっていた。</summary>
        AlreadyExited,

        /// <summary>Ctrl+C で終わった。録画の mp4 は閉じられている。</summary>
        Graceful,

        /// <summary>時間内に終わらず強制終了した。録画の mp4 は壊れている可能性がある（M-E05）。</summary>
        Killed,
    }

    public sealed class EngineOutputEventArgs : EventArgs
    {
        public EngineOutputEventArgs(string line, bool isError)
        {
            Line = line;
            IsError = isError;
        }

        public string Line { get; }

        /// <summary>標準エラーから来た行か。</summary>
        public bool IsError { get; }
    }

    public sealed class EngineExitedEventArgs : EventArgs
    {
        public EngineExitedEventArgs(int exitCode, bool stopRequested)
        {
            ExitCode = exitCode;
            StopRequested = stopRequested;
        }

        public int ExitCode { get; }

        /// <summary>MadoCast が止めた結果の終了か。false なら異常終了（M-E04 など）。</summary>
        public bool StopRequested { get; }
    }

    /// <summary>uxplay.exe 1 回分の起動から終了まで。ReceiverController の単体テストでは偽物に差し替える。</summary>
    public interface IEngineProcess : IDisposable
    {
        /// <summary>出力 1 行ごと。バックグラウンドのスレッドで呼ばれる。</summary>
        event EventHandler<EngineOutputEventArgs> OutputReceived;

        /// <summary>終了したとき（出力をすべて読み終えた後）。バックグラウンドのスレッドで呼ばれる。</summary>
        event EventHandler<EngineExitedEventArgs> Exited;

        /// <summary>起動後のプロセス ID。TCP 接続表との照合に使う。</summary>
        int ProcessId { get; }

        bool HasExited { get; }

        void Start(string fileName, IReadOnlyList<string> arguments, string workingDirectory, IDictionary<string, string> environment);

        /// <summary>Ctrl+C を送り、timeout までに終わらなければ強制終了する。</summary>
        Task<StopResult> StopAsync(TimeSpan timeout);
    }
}
