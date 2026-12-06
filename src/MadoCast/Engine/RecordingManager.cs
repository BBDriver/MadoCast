using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MadoCast.Engine
{
    /// <summary>録画の確定・保存の結果。</summary>
    public sealed class RecordingSaveResult
    {
        public RecordingSaveResult(IReadOnlyList<string> savedFiles, IReadOnlyList<string> failedFiles, Exception error)
        {
            SavedFiles = savedFiles;
            FailedFiles = failedFiles;
            Error = error;
        }

        /// <summary>保存先に置いたファイル（M-I01 にファイル名を出す）。</summary>
        public IReadOnlyList<string> SavedFiles { get; }

        /// <summary>保存できなかった作業フォルダのファイル（M-E05）。作業フォルダに残してあるので、次の確定でもう一度試す。</summary>
        public IReadOnlyList<string> FailedFiles { get; }

        /// <summary>最初に起きたエラー（ログ用）。</summary>
        public Exception Error { get; }

        public bool Succeeded
        {
            get { return FailedFiles.Count == 0; }
        }
    }

    /// <summary>ReceiverController の単体テストで偽物に差し替える口。</summary>
    public interface IRecordingManager
    {
        /// <summary>録画付きで起動する前に、前回の残り（落ちたときなど）を保存先へ逃がす。</summary>
        RecordingSaveResult RescueLeftovers();

        /// <summary>切断・停止のあと、書き終わった録画ファイルを確定して保存先へ移す。</summary>
        RecordingSaveResult SaveFinished(DateTime connectionStartedLocal);
    }

    /// <summary>
    /// uxplay.exe が作業フォルダに書く「rec.番号.形式.mp4」を、「MadoCast_年月日_時分秒.mp4」（接続開始時刻）に
    /// 付け替えて保存先へ移す（内部設計 12 章「録画の方式」、外部設計 C-09）。
    /// </summary>
    public sealed class RecordingManager : IRecordingManager
    {
        // rec.1.H264.AAC.mp4、rec.12.H265.ALAC.mp4 など
        private static readonly Regex RecordingFile = new Regex(
            "^" + Regex.Escape(EngineArguments.RecordingPrefix) + @"\.(\d+)\.[A-Za-z0-9.]+\.mp4$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly string _workDirectory;
        private readonly Func<string> _saveFolder;

        /// <param name="workDirectory">uxplay.exe の作業フォルダ（EnginePaths.WorkDirectory）。</param>
        /// <param name="saveFolder">保存先。設定が変わることがあるので、保存のたびに聞く。</param>
        public RecordingManager(string workDirectory, Func<string> saveFolder)
        {
            if (string.IsNullOrEmpty(workDirectory)) throw new ArgumentException("作業フォルダがありません。", nameof(workDirectory));
            _workDirectory = workDirectory;
            _saveFolder = saveFolder ?? throw new ArgumentNullException(nameof(saveFolder));
        }

        /// <summary>C-09 が空なら「ビデオ\MadoCast」。</summary>
        public static string ResolveSaveFolder(string setting)
        {
            if (!string.IsNullOrWhiteSpace(setting)) return setting;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "MadoCast");
        }

        /// <summary>保存するファイル名。接続開始時刻（ローカル時刻）から作る。</summary>
        public static string FileNameFor(DateTime local)
        {
            return "MadoCast_" + local.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".mp4";
        }

        public RecordingSaveResult RescueLeftovers()
        {
            // 残りの接続開始時刻は分からないので、ファイルの作成時刻で名前を付ける
            return Move(FindRecordings(), f => File.GetCreationTime(f));
        }

        public RecordingSaveResult SaveFinished(DateTime connectionStartedLocal)
        {
            var files = FindRecordings();
            // 1 接続 = 1 ファイル。前の失敗の残りが混ざっていたら、それは作成時刻で名前を付ける
            var newest = files.LastOrDefault();
            return Move(files, f => f == newest ? connectionStartedLocal : File.GetCreationTime(f));
        }

        /// <summary>作業フォルダの録画ファイルを、番号の小さい順に返す。</summary>
        internal IReadOnlyList<string> FindRecordings()
        {
            if (!Directory.Exists(_workDirectory)) return new string[0];

            return Directory.GetFiles(_workDirectory, EngineArguments.RecordingPrefix + ".*.mp4")
                .Select(path => new { path, m = RecordingFile.Match(Path.GetFileName(path)) })
                .Where(x => x.m.Success)
                .OrderBy(x => long.Parse(x.m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Select(x => x.path)
                .ToList();
        }

        private RecordingSaveResult Move(IReadOnlyList<string> files, Func<string, DateTime> timeOf)
        {
            var saved = new List<string>();
            var failed = new List<string>();
            Exception firstError = null;
            if (files.Count == 0) return new RecordingSaveResult(saved, failed, null);

            string folder;
            try
            {
                folder = _saveFolder();
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                return new RecordingSaveResult(saved, files.ToList(), ex);
            }

            foreach (var file in files)
            {
                if (IsInUse(file))
                {
                    // すぐ再接続して、次の接続のファイルを書いている最中。次の確定で移す
                    continue;
                }
                try
                {
                    var target = UniquePath(folder, FileNameFor(timeOf(file)));
                    // 別のドライブでも File.Move は複写して消す。途中で失敗したら元は作業フォルダに残る
                    File.Move(file, target);
                    saved.Add(target);
                }
                catch (Exception ex) when (IsFileError(ex))
                {
                    failed.Add(file);
                    if (firstError == null) firstError = ex;
                }
            }
            return new RecordingSaveResult(saved, failed, firstError);
        }

        /// <summary>同じ秒に 2 つ保存されたときは「_2」「_3」を付ける。</summary>
        internal static string UniquePath(string folder, string fileName)
        {
            var path = Path.Combine(folder, fileName);
            if (!File.Exists(path)) return path;

            var stem = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            for (var i = 2; ; i++)
            {
                path = Path.Combine(folder, stem + "_" + i.ToString(CultureInfo.InvariantCulture) + ext);
                if (!File.Exists(path)) return path;
            }
        }

        private static bool IsInUse(string file)
        {
            try
            {
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch (IOException)
            {
                return File.Exists(file);
            }
            catch (UnauthorizedAccessException)
            {
                // 読み取り専用など。使用中ではないので、移す側でエラーとして扱う
                return false;
            }
        }

        private static bool IsFileError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException;
        }
    }
}
