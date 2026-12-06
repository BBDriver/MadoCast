using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using MadoCast.Engine;
using MadoCast.Services;
using MadoCast.ViewModels;
using MadoCast.Views;

namespace MadoCast
{
    /// <summary>起動時に部品を組み立てて S-01 を開く。</summary>
    public partial class App : Application
    {
        /// <summary>Windows 11 の最初のビルド（内部設計 2 章 N-02）。</summary>
        public const int Windows11Build = 22000;

        private AppSettings _settings;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            Theme.Initialize(this);
            if (Environment.OSVersion.Version.Build < Windows11Build)
            {
                MessageDialog.Show(null, "Windows 11 でのみ動作します。", new[] { "閉じる" }, 0, 0);
                Shutdown();
                return;
            }

            // TODO(2-4): SettingsStore で settings.json から読む。AppLog に書く
            _settings = new AppSettings();
            Action<string, string> log = (category, text) => Trace.WriteLine("[" + category + "] " + text);

            var paths = EnginePaths.ForCurrentApp();
            var scheduler = new DispatcherScheduler(Dispatcher);
            var random = new Random();
            var tables = new IpHelperTables();
            var controller = new ReceiverController(new ReceiverDependencies
            {
                Paths = paths,
                Settings = () => _settings,
                CreateEngine = () => new EngineProcess(),
                CreateMonitor = pid => new ConnectionMonitor(tables, pid),
                NetTables = tables,
                Network = new NetworkProbe(t => log("Network", t)),
                Graphics = new GraphicsSupport(),
                Recording = new RecordingManager(paths.WorkDirectory, () => RecordingManager.ResolveSaveFolder(_settings.RecordingFolder)),
                Classifier = LoadClassifier(paths, log),
                Prompts = new DialogPrompts(() => MainWindow, t => log("UI", t)),
                Scheduler = scheduler,
                NewSessionPin = () => EngineArguments.NewSessionPin(random),
                Log = log,
            });

            var viewModel = new MainViewModel(controller, () => _settings, scheduler, () => DateTime.Now, VersionText(), t => log("UI", t));
            var window = new MainWindow(viewModel, t => log("UI", t));
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Theme.Shutdown();
            base.OnExit(e);
        }

        /// <summary>版数は 3 桁（1.0.0）で出す。</summary>
        public static string VersionText()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v.Major + "." + v.Minor + "." + v.Build;
        }

        /// <summary>messages.json が読めなくても起動はする（uxplay.exe も無ければ「開始」で M-E01 になる）。</summary>
        private static OutputClassifier LoadClassifier(EnginePaths paths, Action<string, string> log)
        {
            try
            {
                return OutputClassifier.Load(paths.MessagesFile);
            }
            catch (Exception ex)
            {
                log("Engine", "messages.json を読めなかった: " + ex.Message);
                return OutputClassifier.FromJson("{\"schemaVersion\":1,\"rules\":[]}");
            }
        }
    }
}
