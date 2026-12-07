using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using MadoCast.Engine;
using MadoCast.Services;
using MadoCast.Services.Diagnostics;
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
            var graphics = new GraphicsSupport();
            var controller = new ReceiverController(new ReceiverDependencies
            {
                Paths = paths,
                Settings = () => _settings,
                CreateEngine = () => new EngineProcess(),
                CreateMonitor = pid => new ConnectionMonitor(tables, pid),
                NetTables = tables,
                Network = new NetworkProbe(t => log("Network", t)),
                Graphics = graphics,
                Recording = new RecordingManager(paths.WorkDirectory, () => RecordingManager.ResolveSaveFolder(_settings.RecordingFolder)),
                Classifier = LoadClassifier(paths, log),
                Prompts = new DialogPrompts(() => MainWindow, t => log("UI", t)),
                Scheduler = scheduler,
                NewSessionPin = () => EngineArguments.NewSessionPin(random),
                Log = log,
            });

            var viewModel = new MainViewModel(controller, () => _settings, scheduler, () => DateTime.Now, VersionText(), t => log("UI", t));
            var window = new MainWindow(viewModel, t => log("UI", t));
            viewModel.SettingsRequested += (s, a) => OpenSettings(window, viewModel, paths, log);
            var checks = Checks.CreateAll(graphics, tables, t => log("Diagnostics", t));
            viewModel.DiagnosticsRequested += (s, a) => OpenDiagnostics(window, controller, checks, paths, log);
            MainWindow = window;
            window.Show();
        }

        /// <summary>S-02 をモーダルで開く。受信は止めない（外部設計 4 章）。</summary>
        private void OpenSettings(Window owner, MainViewModel main, EnginePaths paths, Action<string, string> log)
        {
            var vm = new SettingsViewModel(_settings, SettingsRules.CanWriteFolder);
            vm.LogFolderRequested += (s, a) => OpenFolder(paths.LogDirectory, log);
            new SettingsWindow(vm) { Owner = owner }.ShowDialog();
            if (vm.Result == null) return;

            // TODO(2-4): SettingsStore で settings.json に書く
            _settings = vm.Result;
            log("Settings", "設定を保存した");
            main.OnSettingsSaved();
        }

        /// <summary>S-03 をモーダルで開く。点検は今の受信の様子（受信中か、自分の uxplay.exe の PID）で行う。</summary>
        private void OpenDiagnostics(Window owner, ReceiverController controller, IReadOnlyList<IDiagnosticCheck> checks,
                                     EnginePaths paths, Action<string, string> log)
        {
            var runner = new DiagnosticsRunner(checks, null, t => log("Diagnostics", t));
            var vm = new DiagnosticsViewModel(runner, () => new DiagnosticsContext
            {
                Paths = paths,
                ReceiverName = _settings.ReceiverName,
                EngineProcessId = controller.EngineProcessId,
                IsReceiving = controller.State == ReceiverState.Listening || controller.State == ReceiverState.Connected
                              || controller.State == ReceiverState.Recording,
            }, () => DateTime.Now, VersionText(), Environment.OSVersion.Version.Build, paths.LogDirectory);
            vm.LogFolderRequested += (s, a) => OpenFolder(paths.LogDirectory, log);
            new DiagnosticsWindow(vm, t => log("UI", t)) { Owner = owner }.ShowDialog();
        }

        private static void OpenFolder(string folder, Action<string, string> log)
        {
            try
            {
                System.IO.Directory.CreateDirectory(folder);
                Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception ex)
            {
                log("UI", "フォルダを開けなかった: " + ex.Message);
            }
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
