using System;
using System.Windows.Threading;
using MadoCast.Engine;

namespace MadoCast.Views
{
    /// <summary>IUiScheduler のアプリ側の実装。ReceiverController の処理を UI スレッドに集める（内部設計 5 章「スレッド」）。</summary>
    internal sealed class DispatcherScheduler : IUiScheduler
    {
        private readonly Dispatcher _dispatcher;

        public DispatcherScheduler(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public void Post(Action action)
        {
            _dispatcher.BeginInvoke(action);
        }

        public IDisposable Schedule(TimeSpan delay, Action action)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = delay };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                action();
            };
            timer.Start();
            return new Cancel(timer);
        }

        private sealed class Cancel : IDisposable
        {
            private readonly DispatcherTimer _timer;

            public Cancel(DispatcherTimer timer)
            {
                _timer = timer;
            }

            public void Dispose()
            {
                _timer.Stop();
            }
        }
    }
}
