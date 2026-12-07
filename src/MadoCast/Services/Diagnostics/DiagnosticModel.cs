using System;
using System.Threading.Tasks;
using MadoCast.Engine;

namespace MadoCast.Services.Diagnostics
{
    /// <summary>点検の結果（外部設計 7 章の OK / 注意 / NG）。</summary>
    public enum CheckStatus
    {
        Ok,
        Warning,
        Ng,
    }

    public sealed class CheckResult
    {
        public CheckResult(CheckStatus status, string detail = null, string advice = null)
        {
            Status = status;
            Detail = detail ?? "";
            Advice = advice ?? "";
        }

        public CheckStatus Status { get; }

        /// <summary>結果の補足（「パブリック（home-5G）」「欠け 3 ファイル」など）。画面とコピーに出す。</summary>
        public string Detail { get; }

        /// <summary>注意・NG のときの対処（外部設計 7 章の右端の列）。行を開くと読める。</summary>
        public string Advice { get; }

        public static CheckResult Ok(string detail = null)
        {
            return new CheckResult(CheckStatus.Ok, detail);
        }

        public static CheckResult Warning(string advice, string detail = null)
        {
            return new CheckResult(CheckStatus.Warning, detail, advice);
        }

        public static CheckResult Ng(string advice, string detail = null)
        {
            return new CheckResult(CheckStatus.Ng, detail, advice);
        }

        /// <summary>3 秒で終わらなかった・例外が出た（内部設計 7 章）。</summary>
        public static CheckResult Unknown()
        {
            return new CheckResult(CheckStatus.Warning, "確認できませんでした", "もう一度点検してください。何度も同じなら「結果をコピー」して開発者に送ってください。");
        }

        public string StatusText
        {
            get { return StatusLabel(Status); }
        }

        public static string StatusLabel(CheckStatus status)
        {
            switch (status)
            {
                case CheckStatus.Ok: return "OK";
                case CheckStatus.Warning: return "注意";
                default: return "NG";
            }
        }
    }

    /// <summary>点検のときの MadoCast の様子。</summary>
    public sealed class DiagnosticsContext
    {
        public EnginePaths Paths { get; set; }

        /// <summary>設定の受信名（D-05）。</summary>
        public string ReceiverName { get; set; }

        /// <summary>今動いている自分の uxplay.exe の PID。受信していなければ null（D-05・D-06）。</summary>
        public int? EngineProcessId { get; set; }

        /// <summary>受信待ち・接続中・録画中か（D-05 は受信中だけ確かめられる）。</summary>
        public bool IsReceiving { get; set; }
    }

    /// <summary>点検 1 項目（内部設計 7 章）。</summary>
    public interface IDiagnosticCheck
    {
        /// <summary>D-01 など。</summary>
        string Id { get; }

        string Name { get; }

        /// <summary>対処のボタン（D-02 の「設定を開く」）。無ければ null。</summary>
        string ActionText { get; }

        Task<CheckResult> RunAsync(DiagnosticsContext context);
    }
}
