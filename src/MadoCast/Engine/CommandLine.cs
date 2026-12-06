using System.Collections.Generic;
using System.Text;

namespace MadoCast.Engine
{
    /// <summary>
    /// 引数の配列を、Windows の 1 本のコマンドライン文字列にする。
    /// .NET Framework の ProcessStartInfo には引数を配列で渡す口（ArgumentList）が無いため、
    /// uxplay.exe（MinGW の C ランタイム）が元の配列に戻せるよう、CommandLineToArgvW と同じ規則でくくる。
    /// </summary>
    public static class CommandLine
    {
        public static string Join(IEnumerable<string> args)
        {
            var sb = new StringBuilder();
            foreach (var arg in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                AppendQuoted(sb, arg ?? "");
            }
            return sb.ToString();
        }

        private static void AppendQuoted(StringBuilder sb, string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0)
            {
                sb.Append(arg);
                return;
            }

            sb.Append('"');
            var backslashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (c == '"')
                {
                    // 「"」の前の「\」は倍にし、「"」自体も「\」で逃がす
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                }
                else
                {
                    sb.Append('\\', backslashes);
                    sb.Append(c);
                }
                backslashes = 0;
            }
            // 閉じの「"」の直前の「\」は倍にする
            sb.Append('\\', backslashes * 2);
            sb.Append('"');
        }
    }
}
