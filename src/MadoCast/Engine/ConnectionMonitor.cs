using System;
using System.Threading;

namespace MadoCast.Engine
{
    /// <summary>
    /// 一定の間隔で接続表を読み、ConnectionTracker の判定結果をイベントで知らせる（内部設計 4 章）。
    /// 待ち受けまでは 200ms ごと、そのあとは 500ms ごと。イベントはバックグラウンドのスレッドで呼ばれる。
    /// </summary>
    public sealed class ConnectionMonitor : IConnectionMonitor
    {
        public static readonly TimeSpan ListenPollInterval = TimeSpan.FromMilliseconds(200);
        public static readonly TimeSpan ConnectionPollInterval = TimeSpan.FromMilliseconds(500);

        private readonly INetTables _tables;
        private readonly ConnectionTracker _tracker;
        private readonly Func<DateTime> _clock;
        private readonly object _gate = new object();
        private Timer _timer;
        private bool _disposed;

        public ConnectionMonitor(INetTables tables, int processId)
            : this(tables, new ConnectionTracker(processId), () => DateTime.UtcNow)
        {
        }

        public ConnectionMonitor(INetTables tables, ConnectionTracker tracker, Func<DateTime> clock)
        {
            _tables = tables ?? throw new ArgumentNullException(nameof(tables));
            _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public event EventHandler<ConnectionEvent> Changed;

        /// <summary>表を読めなかったとき。監視は続ける。</summary>
        public event EventHandler<Exception> Failed;

        public void Start()
        {
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(ConnectionMonitor));
                if (_timer != null) return;
                _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _timer?.Dispose();
                _timer = null;
            }
        }

        /// <summary>1 回分の読み取りと判定。テストからも直接呼べる。</summary>
        internal void Poll()
        {
            try
            {
                var entries = _tables.GetTcpEntries();
                foreach (var e in _tracker.Update(entries, _clock()))
                {
                    Changed?.Invoke(this, e);
                }
            }
            catch (Exception ex)
            {
                Failed?.Invoke(this, ex);
            }
            finally
            {
                // 前回の処理が終わってから次を予約する（重なって走らない）
                lock (_gate)
                {
                    if (!_disposed && _timer != null)
                    {
                        _timer.Change(_tracker.IsListening ? ConnectionPollInterval : ListenPollInterval, Timeout.InfiniteTimeSpan);
                    }
                }
            }
        }
    }
}
