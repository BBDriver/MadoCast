using System;
using System.IO;
using System.Text.RegularExpressions;

namespace MadoCast.Services
{
    /// <summary>
    /// 設定の入力チェック（外部設計 6 章）。設定画面は理由を項目の下に赤字で出し、
    /// SettingsStore は反した項目だけを初期値に戻す（内部設計 6 章）。問題が無ければ null を返す。
    /// </summary>
    public static class SettingsRules
    {
        public const int ReceiverNameMaxLength = 24;

        private static readonly Regex ReceiverNameChars = new Regex("^[A-Za-z0-9 -]*$");
        private static readonly Regex FourDigits = new Regex("^[0-9]{4}$");

        /// <summary>C-01: 1〜24 文字、半角英数字・スペース・ハイフンのみ、先頭はハイフン不可。</summary>
        public static string ReceiverNameError(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "受信名を入力してください。";
            if (name.Length > ReceiverNameMaxLength) return "受信名は 24 文字以内にしてください。";
            if (!ReceiverNameChars.IsMatch(name)) return "受信名に使えるのは半角の英数字・スペース・ハイフンだけです。";
            if (name[0] == '-') return "受信名の先頭にハイフンは使えません。";
            return null;
        }

        /// <summary>C-03: PIN の方式が「固定」のときだけ、0001〜9999 の数字 4 桁。</summary>
        public static string FixedPinError(PinMode mode, string pin)
        {
            if (mode != PinMode.Fixed) return null;
            if (pin == null || !FourDigits.IsMatch(pin) || pin == "0000") return "0001〜9999 の数字 4 桁にしてください。";
            return null;
        }

        /// <summary>C-09: 空（初期値の「ビデオ\MadoCast」）か、書き込めるフォルダ。</summary>
        public static string RecordingFolderError(string folder, Func<string, bool> canWrite)
        {
            if (string.IsNullOrWhiteSpace(folder)) return null;
            if (!Path.IsPathRooted(folder) || !Directory.Exists(folder)) return "フォルダが見つかりません。別のフォルダを選んでください。";
            if (canWrite != null && !canWrite(folder)) return "このフォルダには保存できません。別のフォルダを選んでください。";
            return null;
        }

        /// <summary>実際に小さなファイルを作って消せるかで確かめる（アクセス権の計算より確実）。</summary>
        public static bool CanWriteFolder(string folder)
        {
            try
            {
                var probe = Path.Combine(folder, ".madocast-write-test-" + Guid.NewGuid().ToString("N"));
                using (File.Create(probe, 1, FileOptions.DeleteOnClose))
                {
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                return false;
            }
        }
    }
}
