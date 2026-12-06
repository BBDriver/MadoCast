using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MadoCast.Engine;
using MadoCast.Services;

namespace MadoCast.Tests.Engine
{
    /// <summary>UI スレッドの代わり。Post されたものはテストが RunAll で順に回す。</summary>
    internal sealed class FakeScheduler : IUiScheduler
    {
        private readonly Queue<Action> _queue = new Queue<Action>();
        public readonly List<FakeTimer> Timers = new List<FakeTimer>();

        public void Post(Action action)
        {
            _queue.Enqueue(action);
        }

        public IDisposable Schedule(TimeSpan delay, Action action)
        {
            var t = new FakeTimer(delay, action);
            Timers.Add(t);
            return t;
        }

        public void RunAll()
        {
            while (_queue.Count > 0) _queue.Dequeue()();
        }

        public FakeTimer ActiveTimer
        {
            get { return Timers.LastOrDefault(t => !t.Disposed); }
        }

        internal sealed class FakeTimer : IDisposable
        {
            private readonly Action _action;

            public FakeTimer(TimeSpan delay, Action action)
            {
                Delay = delay;
                _action = action;
            }

            public TimeSpan Delay { get; }
            public bool Disposed { get; private set; }

            public void Fire()
            {
                if (!Disposed) _action();
            }

            public void Dispose()
            {
                Disposed = true;
            }
        }
    }

    internal sealed class FakeEngine : IEngineProcess
    {
        private static int _nextPid = 5000;

        public event EventHandler<EngineOutputEventArgs> OutputReceived;
        public event EventHandler<EngineExitedEventArgs> Exited;

        public int ProcessId { get; private set; }
        public bool HasExited { get; private set; }
        public IReadOnlyList<string> Arguments { get; private set; }
        public IDictionary<string, string> Environment { get; private set; }
        public string WorkingDirectory { get; private set; }
        public Exception StartThrows { get; set; }
        public StopResult StopResult { get; set; } = StopResult.Graceful;
        public int StopCalls { get; private set; }
        public bool Disposed { get; private set; }

        public void Start(string fileName, IReadOnlyList<string> arguments, string workingDirectory, IDictionary<string, string> environment)
        {
            if (StartThrows != null) throw StartThrows;
            ProcessId = _nextPid++;
            Arguments = arguments;
            WorkingDirectory = workingDirectory;
            Environment = environment;
        }

        public Task<StopResult> StopAsync(TimeSpan timeout)
        {
            StopCalls++;
            if (HasExited) return Task.FromResult(StopResult.AlreadyExited);
            HasExited = true;
            // 本物と同じく、止めたあとにも終了の通知が来る（StopRequested = true）
            Exited?.Invoke(this, new EngineExitedEventArgs(0, true));
            return Task.FromResult(StopResult);
        }

        public void Emit(string line)
        {
            OutputReceived?.Invoke(this, new EngineOutputEventArgs(line, false));
        }

        public void Crash(int exitCode)
        {
            HasExited = true;
            Exited?.Invoke(this, new EngineExitedEventArgs(exitCode, false));
        }

        public string ValueOf(string option)
        {
            var i = Arguments.ToList().IndexOf(option);
            return i >= 0 && i + 1 < Arguments.Count ? Arguments[i + 1] : null;
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    internal sealed class FakeMonitor : IConnectionMonitor
    {
        public FakeMonitor(int pid)
        {
            ProcessId = pid;
        }

        public event EventHandler<ConnectionEvent> Changed;
        public event EventHandler<Exception> Failed;

        public int ProcessId { get; }
        public bool Started { get; private set; }
        public bool Disposed { get; private set; }

        public void Start()
        {
            Started = true;
        }

        public void Raise(ConnectionEventKind kind, string peer = "192.168.40.177")
        {
            Changed?.Invoke(this, new ConnectionEvent(kind, kind == ConnectionEventKind.ListeningStarted ? null : System.Net.IPAddress.Parse(peer)));
        }

        public void Fail()
        {
            Failed?.Invoke(this, new InvalidOperationException("x"));
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    internal sealed class FakeNetTables : INetTables
    {
        public List<TcpEntry> Tcp = new List<TcpEntry>();
        public List<UdpEntry> Udp = new List<UdpEntry>();

        public IReadOnlyList<TcpEntry> GetTcpEntries()
        {
            return Tcp;
        }

        public IReadOnlyList<UdpEntry> GetUdpEntries()
        {
            return Udp;
        }
    }

    internal sealed class FakeNetwork : INetworkStatus
    {
        public NetworkStatus Status = NetworkStatus.Private;

        public NetworkStatus Check()
        {
            return Status;
        }
    }

    internal sealed class FakeGraphics : IGraphicsSupport
    {
        public bool D3D12 = true;

        public bool IsD3D12Available()
        {
            return D3D12;
        }
    }

    internal sealed class FakeRecording : IRecordingManager
    {
        public readonly List<DateTime> SaveCalls = new List<DateTime>();
        public int RescueCalls;
        public RecordingSaveResult NextSave = Ok(@"C:\Videos\MadoCast\MadoCast_20261207_211530.mp4");

        public static RecordingSaveResult Ok(params string[] files)
        {
            return new RecordingSaveResult(files, new string[0], null);
        }

        public static RecordingSaveResult Fail()
        {
            return new RecordingSaveResult(new string[0], new[] { "rec.1.H264.AAC.mp4" }, new IOException("ディスクがいっぱい"));
        }

        public RecordingSaveResult RescueLeftovers()
        {
            RescueCalls++;
            return Ok();
        }

        public RecordingSaveResult SaveFinished(DateTime connectionStartedLocal)
        {
            SaveCalls.Add(connectionStartedLocal);
            return NextSave;
        }
    }

    internal sealed class FakePrompts : IUserPrompts
    {
        public int NoNetworkShown;
        public int PublicAsked;
        public int StopRecordingAsked;
        public bool PublicAnswer = true;
        public bool StopRecordingAnswer = true;

        public void ShowNoNetwork()
        {
            NoNetworkShown++;
        }

        public Task<bool> ConfirmPublicNetworkAsync()
        {
            PublicAsked++;
            return Task.FromResult(PublicAnswer);
        }

        public Task<bool> ConfirmStopRecordingAsync()
        {
            StopRecordingAsked++;
            return Task.FromResult(StopRecordingAnswer);
        }
    }

    /// <summary>ReceiverController と偽物の部品一式。</summary>
    internal sealed class ReceiverRig
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 7, 21, 15, 30);

        public readonly FakeScheduler Scheduler = new FakeScheduler();
        public readonly FakeNetTables NetTables = new FakeNetTables();
        public readonly FakeNetwork Network = new FakeNetwork();
        public readonly FakeGraphics Graphics = new FakeGraphics();
        public readonly FakeRecording Recording = new FakeRecording();
        public readonly FakePrompts Prompts = new FakePrompts();
        public readonly List<FakeEngine> Engines = new List<FakeEngine>();
        public readonly List<FakeMonitor> Monitors = new List<FakeMonitor>();
        public readonly List<ReceiverMessage> Messages = new List<ReceiverMessage>();
        public readonly List<string> Logs = new List<string>();
        public readonly List<ReceiverState> States = new List<ReceiverState>();
        public AppSettings Settings = new AppSettings();
        public Exception NextEngineStartThrows;
        public StopResult NextEngineStopResult = StopResult.Graceful;
        public DateTime Clock = Now;
        public readonly ReceiverController Controller;

        public ReceiverRig()
        {
            var root = Path.Combine(Path.GetTempPath(), "MadoCast.Tests.Rig");
            Controller = new ReceiverController(new ReceiverDependencies
            {
                Paths = new EnginePaths(Path.Combine(root, "app"), Path.Combine(root, "local")),
                Settings = () => Settings,
                CreateEngine = () =>
                {
                    var e = new FakeEngine { StartThrows = NextEngineStartThrows, StopResult = NextEngineStopResult };
                    Engines.Add(e);
                    return e;
                },
                CreateMonitor = pid =>
                {
                    var m = new FakeMonitor(pid);
                    Monitors.Add(m);
                    return m;
                },
                NetTables = NetTables,
                Network = Network,
                Graphics = Graphics,
                Recording = Recording,
                Classifier = OutputClassifier.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "messages.json")),
                Prompts = Prompts,
                Scheduler = Scheduler,
                Now = () => Clock,
                NewSessionPin = () => "0042",
                SystemRoot = @"C:\WINDOWS",
                Log = (c, t) => Logs.Add("[" + c + "] " + t),
            });
            Controller.MessageRaised += (s, m) => Messages.Add(m);
            Controller.StateChanged += (s, e) =>
            {
                if (States.Count == 0 || States[States.Count - 1] != Controller.State) States.Add(Controller.State);
            };
        }

        public FakeEngine Engine
        {
            get { return Engines.Last(); }
        }

        public FakeMonitor Monitor
        {
            get { return Monitors.Last(); }
        }

        public ReceiverState State
        {
            get { return Controller.State; }
        }

        public ReceiverMessageId[] MessageIds
        {
            get { return Messages.Select(m => m.Id).ToArray(); }
        }

        public void Run(Task task)
        {
            // 偽物はすべてその場で終わるので、Task はここで完了している
            if (!task.IsCompleted) throw new InvalidOperationException("Task が同期的に終わらなかった");
            task.GetAwaiter().GetResult();
            Scheduler.RunAll();
        }

        public T Run<T>(Task<T> task)
        {
            if (!task.IsCompleted) throw new InvalidOperationException("Task が同期的に終わらなかった");
            var r = task.GetAwaiter().GetResult();
            Scheduler.RunAll();
            return r;
        }

        public void Start()
        {
            Run(Controller.StartAsync());
        }

        public void Listen()
        {
            Monitor.Raise(ConnectionEventKind.ListeningStarted);
            Scheduler.RunAll();
        }

        public void Connect()
        {
            Monitor.Raise(ConnectionEventKind.Connected);
            Scheduler.RunAll();
        }

        public void Disconnect()
        {
            Monitor.Raise(ConnectionEventKind.Disconnected);
            Scheduler.RunAll();
        }

        public void Output(string line)
        {
            Engine.Emit(line);
            Scheduler.RunAll();
        }

        public void Crash(int exitCode = 1)
        {
            Engine.Crash(exitCode);
            Scheduler.RunAll();
        }

        /// <summary>開始 → 受信待ちまで進める。</summary>
        public ReceiverRig Listening()
        {
            Start();
            Listen();
            return this;
        }

        /// <summary>「録画する」オンで開始 → 接続して録画中まで進める。</summary>
        public ReceiverRig RecordingConnected()
        {
            Run(Controller.SetRecordEnabledAsync(true));
            Listening();
            Connect();
            return this;
        }

        public static Win32Exception FileNotFound()
        {
            return new Win32Exception(2);
        }
    }
}
