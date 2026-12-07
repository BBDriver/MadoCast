using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace MadoCast.Services.Diagnostics
{
    /// <summary>
    /// 8 項目を上から順に点検する（内部設計 7 章）。1 項目 3 秒で打ち切って「注意（確認できませんでした）」にする。
    /// 点検は OS を待つことがあるのでバックグラウンドで動かし、結果は await の続きで呼び出し元のスレッドに返る。
    /// </summary>
    public sealed class DiagnosticsRunner
    {
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

        private readonly IReadOnlyList<IDiagnosticCheck> _checks;
        private readonly TimeSpan _timeout;
        private readonly Action<string> _log;

        public DiagnosticsRunner(IReadOnlyList<IDiagnosticCheck> checks, TimeSpan? timeout = null, Action<string> log = null)
        {
            _checks = checks ?? throw new ArgumentNullException(nameof(checks));
            _timeout = timeout ?? DefaultTimeout;
            _log = log ?? (_ => { });
        }

        public IReadOnlyList<IDiagnosticCheck> Checks
        {
            get { return _checks; }
        }

        /// <summary>1 項目終わるごとに onResult を呼ぶ（index, 結果）。</summary>
        public async Task<IReadOnlyList<CheckResult>> RunAsync(DiagnosticsContext context, Action<int, CheckResult> onResult)
        {
            var results = new List<CheckResult>();
            for (var i = 0; i < _checks.Count; i++)
            {
                var result = await RunOneAsync(_checks[i], context);
                _log("診断 " + _checks[i].Id + " " + result.StatusText + " " + result.Detail);
                results.Add(result);
                onResult?.Invoke(i, result);
            }
            return results;
        }

        private async Task<CheckResult> RunOneAsync(IDiagnosticCheck check, DiagnosticsContext context)
        {
            try
            {
                var work = Task.Run(() => check.RunAsync(context));
                var finished = await Task.WhenAny(work, Task.Delay(_timeout));
                if (finished != work)
                {
                    _log("診断 " + check.Id + " が " + _timeout.TotalSeconds + " 秒で終わらなかった");
                    return CheckResult.Unknown();
                }
                return await work ?? CheckResult.Unknown();
            }
            catch (Exception ex)
            {
                _log("診断 " + check.Id + " で例外: " + ex.Message);
                return CheckResult.Unknown();
            }
        }

        /// <summary>
        /// 「結果をコピー」のテキスト（内部設計 7 章「結果のコピー」）。友達がそのまま送れるよう、ログの場所も添える。
        /// </summary>
        public static string FormatReport(string version, int windowsBuild, DateTime now,
                                          IReadOnlyList<IDiagnosticCheck> checks, IReadOnlyList<CheckResult> results, string logDirectory)
        {
            var sb = new StringBuilder();
            sb.Append("MadoCast ").Append(version).Append(" / Windows 11 ").Append(windowsBuild)
              .Append(" / ").Append(now.ToString("yyyy-MM-dd HH:mm")).Append("\r\n");
            for (var i = 0; i < checks.Count; i++)
            {
                sb.Append(checks[i].Id).Append(' ').Append(checks[i].Name);
                if (i < results.Count && results[i] != null)
                {
                    sb.Append(' ').Append(results[i].StatusText);
                    if (results[i].Detail.Length > 0) sb.Append(' ').Append(results[i].Detail);
                }
                else
                {
                    sb.Append(" 未点検");
                }
                sb.Append("\r\n");
            }
            sb.Append("ログ: ").Append(logDirectory).Append("\r\n");
            return sb.ToString();
        }
    }
}
