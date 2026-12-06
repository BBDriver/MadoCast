using System;
using System.Collections.Generic;
using System.IO;

namespace MadoCast.Engine
{
    /// <summary>
    /// 受信エンジンまわりのパス（内部設計 4 章「子プロセスの環境」、9 章、10 章）。
    /// インストール先と %LOCALAPPDATA% を受け取って組み立てるだけの純粋なクラス。
    /// </summary>
    public sealed class EnginePaths
    {
        public EnginePaths(string appDirectory, string localAppData)
        {
            if (string.IsNullOrEmpty(appDirectory)) throw new ArgumentException("インストール先がありません。", nameof(appDirectory));
            if (string.IsNullOrEmpty(localAppData)) throw new ArgumentException("LOCALAPPDATA がありません。", nameof(localAppData));

            AppDirectory = appDirectory;
            EngineDirectory = Path.Combine(appDirectory, "engine");
            BinDirectory = Path.Combine(EngineDirectory, "bin");
            UxplayExe = Path.Combine(BinDirectory, "uxplay.exe");
            PluginDirectory = Path.Combine(EngineDirectory, "lib", "gstreamer-1.0");
            PluginScanner = Path.Combine(EngineDirectory, "libexec", "gstreamer-1.0", "gst-plugin-scanner.exe");
            RcFile = Path.Combine(EngineDirectory, "uxplayrc");
            MessagesFile = Path.Combine(EngineDirectory, "messages.json");
            ManifestFile = Path.Combine(EngineDirectory, "manifest.json");

            DataDirectory = Path.Combine(localAppData, "MadoCast");
            WorkDirectory = Path.Combine(DataDirectory, "engine-home");
            RegistryFile = Path.Combine(DataDirectory, "gst-registry.bin");
            LogDirectory = Path.Combine(DataDirectory, "logs");
        }

        /// <summary>MadoCast.exe のあるフォルダ（インストール先、または zip の展開先）。</summary>
        public string AppDirectory { get; }
        public string EngineDirectory { get; }
        public string BinDirectory { get; }
        public string UxplayExe { get; }
        public string PluginDirectory { get; }
        public string PluginScanner { get; }
        public string RcFile { get; }
        public string MessagesFile { get; }
        public string ManifestFile { get; }

        /// <summary>%LOCALAPPDATA%\MadoCast。アンインストールで消える。</summary>
        public string DataDirectory { get; }

        /// <summary>uxplay.exe のカレントフォルダ兼 HOME。録画ファイル rec.*.mp4 もここに書かれる。</summary>
        public string WorkDirectory { get; }
        public string RegistryFile { get; }
        public string LogDirectory { get; }

        /// <summary>実行中の MadoCast.exe と、利用者の %LOCALAPPDATA% から作る。</summary>
        public static EnginePaths ForCurrentApp()
        {
            return new EnginePaths(
                AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        }

        /// <summary>
        /// uxplay.exe に渡す環境変数。GStreamer の探索先を同梱物に固定し、
        /// PATH は engine\bin と Windows のフォルダだけにして、他のアプリが入れた同名 DLL を拾わないようにする
        /// （製造前の検証と同じ構成）。
        /// </summary>
        public IDictionary<string, string> BuildEnvironment(string systemRoot)
        {
            if (string.IsNullOrEmpty(systemRoot)) throw new ArgumentException("SystemRoot がありません。", nameof(systemRoot));

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["PATH"] = string.Join(";", BinDirectory, Path.Combine(systemRoot, "System32"), systemRoot),
                ["HOME"] = WorkDirectory,
                ["GST_PLUGIN_SYSTEM_PATH_1_0"] = PluginDirectory,
                ["GST_PLUGIN_PATH_1_0"] = PluginDirectory,
                ["GST_PLUGIN_SCANNER"] = PluginScanner,
                ["GST_REGISTRY_1_0"] = RegistryFile,
            };
        }
    }
}
