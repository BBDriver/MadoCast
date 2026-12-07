using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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
        private SettingsStore _store;
        private AppLog _log;
        private SingleInstance _single;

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

            // 多重起動の防止（M-W04）。2 つ目は 1 つ目を前に出して終わる
            _single = new SingleInstance();
            if (!_single.IsFirst)
            {
                _single.SignalFirst();
                MessageDialog.Show(null, MessageTexts.W04AlreadyRunning, new[] { MessageTexts.W04ShowExisting }, 0, 0);
                // ダイアログの裏に回った 1 つ目を、閉じたあとにもう一度前に出す
                _single.SignalFirst();
                Shutdown();
                return;
            }

            var paths = EnginePaths.ForCurrentApp();
            _log = new AppLog(paths.LogDirectory, () => DateTime.Now);
            Action<string, string> log = _log.Write;

            _store = SettingsStore.ForCurrentUser();
            var loaded = _store.Load();
            _settings = loaded.Settings;
            foreach (var line in AppLog.HeaderLines(VersionText(), ReadUxplayCommit(paths.ManifestFile), Environment.OSVersion.Version.Build,
                                                    SafeAdapterNames(), _settings))
            {
                log("App", line);
            }
            if (loaded.WasBroken) _log.Write(LogLevel.Warn, "Settings", "settings.json が壊れていたため settings.json.bak に退避し、初期値で起動した（M-E06）");
            if (loaded.ResetItems.Count > 0) _log.Write(LogLevel.Warn, "Settings", "初期値に戻した項目: " + string.Join(", ", loaded.ResetItems));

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
            var window = new MainWindow(viewModel, t => log("UI", t), loaded.Window);
            viewModel.SettingsRequested += (s, a) => OpenSettings(window, viewModel, paths, log);
            var checks = Checks.CreateAll(graphics, tables, t => log("Diagnostics", t));
            viewModel.DiagnosticsRequested += (s, a) => OpenDiagnostics(window, controller, checks, paths, log);
            // 終了時に位置（と設定）を書く
            window.Closed += (s, a) => SaveSettings(window.LastPosition, log);
            MainWindow = window;

            _single.Listen(() => Dispatcher.BeginInvoke(new Action(() =>
            {
                log("App", "2 つ目の MadoCast が起動されたので画面を前に出す（M-W04）");
                window.BringToFront();
            })));
            AwesomeTitleBar.Install(t => log("UI", t));

            window.Show();
            if (loaded.WasBroken) viewModel.ShowError(MessageTexts.E06SettingsReset);
        }

        private void SaveSettings(WindowPosition? position, Action<string, string> log)
        {
            try
            {
                _store.Save(_settings, position);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                // 書けなくても受信は続ける。次の起動は前回の値か初期値
                log("Settings", "settings.json に書けなかった: " + ex.Message);
            }
        }

        /// <summary>ログの先頭に書く UxPlay の版（manifest.json のコミット番号）。読めなければ null。</summary>
        private static string ReadUxplayCommit(string manifestFile)
        {
            try
            {
                using (var stream = System.IO.File.OpenRead(manifestFile))
                {
                    var m = (EngineManifestHeader)new DataContractJsonSerializer(typeof(EngineManifestHeader)).ReadObject(stream);
                    return m?.UxplayCommit;
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is SerializationException)
            {
                return null;
            }
        }

        private static IEnumerable<string> SafeAdapterNames()
        {
            try
            {
                return Interop.User32.DisplayAdapterNames();
            }
            catch (Exception ex) when (ex is ExternalException || ex is EntryPointNotFoundException)
            {
                return new string[0];
            }
        }

        [DataContract]
        private sealed class EngineManifestHeader
        {
            [DataMember(Name = "uxplayCommit")]
            public string UxplayCommit { get; set; }
        }

        /// <summary>S-02 をモーダルで開く。受信は止めない（外部設計 4 章）。</summary>
        private void OpenSettings(Window owner, MainViewModel main, EnginePaths paths, Action<string, string> log)
        {
            var vm = new SettingsViewModel(_settings, SettingsRules.CanWriteFolder);
            vm.LogFolderRequested += (s, a) => OpenFolder(paths.LogDirectory, log);
            new SettingsWindow(vm) { Owner = owner }.ShowDialog();
            if (vm.Result == null) return;

            _settings = vm.Result;
            SaveSettings((owner as MainWindow)?.LastPosition, log);
            log("Settings", "設定を保存した " + AppLog.DescribeSettings(_settings));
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
            if (_log != null)
            {
                _log.Write("App", "終了");
                _log.Dispose();
            }
            _single?.Dispose();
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
