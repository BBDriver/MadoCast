using System;
using System.Threading;

namespace MadoCast.Services
{
    /// <summary>
    /// 多重起動の防止（内部設計 6 章、M-W04）。名前付き Mutex で 1 つ目を決め、
    /// 2 つ目は名前付きイベントを立てて 1 つ目に「画面を前に出して」と知らせる。
    /// 名前は「Local\」付きなので、同じサインインの中だけで効く。
    /// </summary>
    public sealed class SingleInstance : IDisposable
    {
        public const string DefaultMutexName = @"Local\MadoCast.SingleInstance";
        public const string DefaultEventName = @"Local\MadoCast.Activate";

        private readonly Mutex _mutex;
        private readonly EventWaitHandle _activate;
        private RegisteredWaitHandle _wait;

        public SingleInstance(string mutexName = DefaultMutexName, string eventName = DefaultEventName)
        {
            bool createdNew;
            _mutex = new Mutex(true, mutexName, out createdNew);
            IsFirst = createdNew;
            _activate = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
        }

        /// <summary>自分が 1 つ目か。2 つ目なら SignalFirst のあと終了する。</summary>
        public bool IsFirst { get; }

        /// <summary>
        /// 1 つ目だけ: 2 つ目に知らされたら onActivate を呼ぶ（スレッドプールから。画面側で UI スレッドに移す）。
        /// </summary>
        public void Listen(Action onActivate)
        {
            if (!IsFirst) throw new InvalidOperationException("1 つ目の MadoCast だけが待ち受ける。");
            if (onActivate == null) throw new ArgumentNullException(nameof(onActivate));
            _wait?.Unregister(null);
            _wait = ThreadPool.RegisterWaitForSingleObject(_activate, (state, timedOut) => onActivate(), null, Timeout.Infinite, false);
        }

        /// <summary>2 つ目: 1 つ目に画面を前に出させる。</summary>
        public void SignalFirst()
        {
            // 前に出す権利は、利用者が今起動した（＝前面にいる）こちらにある。1 つ目へ譲ってから知らせる
            Interop.User32.AllowSetForegroundWindow(Interop.User32.AsfwAny);
            _activate.Set();
        }

        public void Dispose()
        {
            _wait?.Unregister(null);
            _wait = null;
            if (IsFirst)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // 別のスレッドから Dispose したとき。プロセスの終了で解放される
                }
            }
            _mutex.Dispose();
            _activate.Dispose();
        }
    }
}
