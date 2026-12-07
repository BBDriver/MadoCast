using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MadoCast.Services
{
    public enum LogLevel
    {
        Info,
        Warn,
        Error,
    }

    /// <summary>
    /// ログ（内部設計 6 章）。起動ごとに 1 ファイル、古いものから消して 10 個に保つ。1 ファイル 10MB まで。
    /// どのスレッドから書いてもよい（uxplay.exe の出力は別スレッドから届く）。書けなくてもアプリは止めない。
    /// </summary>
    public sealed class AppLog : IDisposable
    {
        public const int KeepFiles = 10;
        public const long MaxBytes = 10L * 1024 * 1024;
        public const string LimitReachedText = "ログ上限に達しました";
        public const string FilePrefix = "MadoCast_";

        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        private readonly object _gate = new object();
        private readonly Func<DateTime> _now;
        private readonly long _maxBytes;
        private StreamWriter _writer;
        private long _written;
        private bool _full;

        /// <summary>logDirectory に起動時刻の名前でファイルを作る。作れなければ何も書かない。</summary>
        public AppLog(string logDirectory, Func<DateTime> now, long maxBytes = MaxBytes)
        {
            _now = now ?? (() => DateTime.Now);
            _maxBytes = maxBytes;
            try
            {
                Directory.CreateDirectory(logDirectory);
                // 新しいファイルを含めて 10 個になるよう、先に古いものを消す
                Prune(logDirectory, KeepFiles - 1);
                FilePath = Path.Combine(logDirectory, FileNameFor(_now()));
                var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                _written = stream.Length;
                _writer = new StreamWriter(stream, Utf8) { AutoFlush = true };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                FilePath = null;
                _writer = null;
            }
        }

        /// <summary>書いているファイル。作れなかったときは null。</summary>
        public string FilePath { get; }

        /// <summary>MadoCast_20261207_211530.log</summary>
        public static string FileNameFor(DateTime started)
        {
            return FilePrefix + started.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".log";
        }

        /// <summary>MadoCast_*.log を名前（＝起動時刻）の新しい順に keep 個残して消す。消せないものは飛ばす。</summary>
        public static void Prune(string logDirectory, int keep)
        {
            if (!Directory.Exists(logDirectory)) return;
            var old = Directory.GetFiles(logDirectory, FilePrefix + "*.log")
                               .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                               .Skip(Math.Max(0, keep));
            foreach (var f in old)
            {
                try
                {
                    File.Delete(f);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // ほかのアプリが開いているなど。次の起動で消す
                }
            }
        }

        /// <summary>2026-12-07 21:15:30.123 [INFO ] [Engine] 受信待ちになりました</summary>
        public static string FormatLine(DateTime time, LogLevel level, string category, string text)
        {
            string tag;
            switch (level)
            {
                case LogLevel.Warn: tag = "WARN "; break;
                case LogLevel.Error: tag = "ERROR"; break;
                default: tag = "INFO "; break;
            }
            // 1 行 1 件にするため、複数行の文（例外のスタックトレース）は行をつなぐ
            var oneLine = (text ?? "").Replace("\r\n", " | ").Replace('\n', ' ').Replace('\r', ' ');
            return time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " [" + tag + "] [" + category + "] " + oneLine;
        }

        /// <summary>
        /// 部品が書く文から種類を決める。部品は Action&lt;category, text&gt; で書くので、
        /// 失敗を表す決まった言い方で WARN・ERROR を分ける（uxplay.exe の出力は加工せず INFO）。
        /// </summary>
        public static LogLevel LevelFor(string category, string text)
        {
            if (category == "uxplay" || string.IsNullOrEmpty(text)) return LogLevel.Info;
            if (text.StartsWith("エラー ", StringComparison.Ordinal) || text.StartsWith("異常終了", StringComparison.Ordinal)
                || text.Contains("例外")) return LogLevel.Error;
            if (text.Contains("なかった") || text.Contains("できない") || text.Contains("使えない") || text.Contains("待ち受けない") || text.Contains("出せない")) return LogLevel.Warn;
            return LogLevel.Info;
        }

        public void Write(string category, string text)
        {
            Write(LevelFor(category, text), category, text);
        }

        public void Write(LogLevel level, string category, string text)
        {
            var line = FormatLine(_now(), level, category, text) + "\r\n";
            System.Diagnostics.Debug.Write(line);
            lock (_gate)
            {
                if (_writer == null || _full) return;
                var size = Utf8.GetByteCount(line);
                var limitLine = FormatLine(_now(), LogLevel.Warn, "Log", LimitReachedText) + "\r\n";
                try
                {
                    // 上限の印を書く分は空けておく
                    if (_written + size + Utf8.GetByteCount(limitLine) > _maxBytes)
                    {
                        _writer.Write(limitLine);
                        _full = true;
                        return;
                    }
                    _writer.Write(line);
                    _written += size;
                }
                catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
                {
                    // ディスクがいっぱいなど。以降は書かない
                    _full = true;
                }
            }
        }

        /// <summary>先頭に書く行（内部設計 6 章: 版数、UxPlay、Windows、GPU、設定の全項目）。固定 PIN は伏せる。</summary>
        public static IEnumerable<string> HeaderLines(string version, string uxplayCommit, int windowsBuild, IEnumerable<string> gpus, AppSettings settings)
        {
            yield return "MadoCast " + version;
            yield return "UxPlay " + (string.IsNullOrEmpty(uxplayCommit) ? "（不明）" : uxplayCommit);
            yield return "Windows 11 ビルド " + windowsBuild.ToString(CultureInfo.InvariantCulture);
            var gpuList = gpus?.Where(g => !string.IsNullOrWhiteSpace(g)).ToList() ?? new List<string>();
            yield return "GPU " + (gpuList.Count == 0 ? "（不明）" : string.Join(" / ", gpuList));
            yield return "設定 " + DescribeSettings(settings);
        }

        public static string DescribeSettings(AppSettings s)
        {
            return string.Join(" ", new[]
            {
                "receiverName=" + s.ReceiverName,
                "pinMode=" + s.PinMode,
                "fixedPin=****",
                "frameRate=" + s.FrameRate,
                "resolution=" + (s.Resolution == VideoResolution.Hd720 ? "1280x720" : "1920x1080"),
                "useH265=" + (s.UseH265 ? "true" : "false"),
                "videoSink=" + s.VideoSink,
                "audioEnabled=" + (s.AudioEnabled ? "true" : "false"),
                "recordingFolder=" + (string.IsNullOrEmpty(s.RecordingFolder) ? "（初期値）" : s.RecordingFolder),
            });
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _writer?.Dispose();
                _writer = null;
            }
        }
    }
}
