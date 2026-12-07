using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MadoCast.Engine;
using MadoCast.Interop;

namespace MadoCast.Services.Diagnostics
{
    /// <summary>
    /// 外部設計 7 章の 8 項目。判定は static の Evaluate に分け、OS から読む部分は差し替えられるようにする。
    /// 対処の文は外部設計 7 章の右端の列のまま。
    /// </summary>
    public static class Checks
    {
        /// <summary>アプリで使う 8 項目を上から順に。</summary>
        public static IReadOnlyList<IDiagnosticCheck> CreateAll(IGraphicsSupport graphics, INetTables tables, Action<string> log)
        {
            var probe = new NetworkProbe(log);
            return new IDiagnosticCheck[]
            {
                new NetworkConnectionCheck(probe.Read),
                new NetworkCategoryCheck(probe.Read),
                new FirewallCheck(Firewall.ReadRules),
                new VpnCheck(VpnCheck.ReadAdapters),
                new MdnsCheck(() => MdnsQuery.Browse(TimeSpan.FromSeconds(2))),
                new PortCheck(tables, PortCheck.ProcessName, PortCheck.ReadExcludedRanges),
                new EngineFilesCheck(),
                new GraphicsCheck(graphics),
            };
        }
    }

    /// <summary>決まった中身の点検の共通部分。</summary>
    public abstract class DiagnosticCheck : IDiagnosticCheck
    {
        protected DiagnosticCheck(string id, string name, string actionText = null)
        {
            Id = id;
            Name = name;
            ActionText = actionText;
        }

        public string Id { get; }
        public string Name { get; }
        public string ActionText { get; }

        public Task<CheckResult> RunAsync(DiagnosticsContext context)
        {
            return Task.FromResult(Run(context));
        }

        protected abstract CheckResult Run(DiagnosticsContext context);
    }

    // ------------------------------------------------------------------ D-01

    public sealed class NetworkConnectionCheck : DiagnosticCheck
    {
        public const string Advice = "Wi-Fi に接続してからもう一度点検してください";
        private readonly Func<NetworkSnapshot> _read;

        public NetworkConnectionCheck(Func<NetworkSnapshot> read) : base("D-01", "ネットワーク接続")
        {
            _read = read;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            return Evaluate(_read());
        }

        public static CheckResult Evaluate(NetworkSnapshot s)
        {
            return s.HasLan ? CheckResult.Ok() : CheckResult.Ng(Advice, "Wi-Fi・有線 LAN とも未接続");
        }
    }

    // ------------------------------------------------------------------ D-02

    public sealed class NetworkCategoryCheck : DiagnosticCheck
    {
        public const string Advice = "「パブリック」では iPhone から見えません。自宅の Wi-Fi なら「プライベート」に変えてください";
        private readonly Func<NetworkSnapshot> _read;

        public NetworkCategoryCheck(Func<NetworkSnapshot> read) : base("D-02", "ネットワークの種類", "設定を開く")
        {
            _read = read;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            return Evaluate(_read());
        }

        /// <summary>すべてプライベート（またはドメイン）なら OK、パブリックが 1 つでもあれば NG。名前も添える（内部設計 7 章）。</summary>
        public static CheckResult Evaluate(NetworkSnapshot s)
        {
            if (s.Networks == null) return CheckResult.Unknown();
            if (s.Networks.Count == 0) return CheckResult.Ng(Advice, "つながっているネットワークがありません");
            var detail = string.Join("、", s.Networks.Select(n => Label(n.Category) + "（" + n.Name + "）"));
            return s.Networks.Any(n => n.Category == NetworkCategory.Public) ? CheckResult.Ng(Advice, detail) : CheckResult.Ok(detail);
        }

        private static string Label(NetworkCategory c)
        {
            switch (c)
            {
                case NetworkCategory.Private: return "プライベート";
                case NetworkCategory.Domain: return "ドメイン";
                default: return "パブリック";
            }
        }
    }

    // ------------------------------------------------------------------ D-03

    public sealed class FirewallCheck : DiagnosticCheck
    {
        public const string Advice = "インストーラーをもう一度実行するか、次の起動時に出る Windows の確認で「プライベート」を許可してください";
        private const int PrivateProfile = 2;
        private readonly Func<IReadOnlyList<FirewallRuleInfo>> _read;

        internal FirewallCheck(Func<IReadOnlyList<FirewallRuleInfo>> read) : base("D-03", "ファイアウォールの許可")
        {
            _read = read;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            return Evaluate(_read(), context.Paths.UxplayExe);
        }

        /// <summary>
        /// 同梱の uxplay.exe を対象に、プライベートで受信を許可する有効な規則があれば OK（インストーラーの「MadoCast」でも、
        /// zip 版で Windows の確認から作られた規則でもよい）。プライベートで受信を止める規則があれば、許可より優先されるので NG。
        /// </summary>
        internal static CheckResult Evaluate(IReadOnlyList<FirewallRuleInfo> rules, string uxplayExe)
        {
            var mine = rules.Where(r => r.Enabled && r.Inbound && (r.Profiles & PrivateProfile) != 0 && SamePath(r.ApplicationName, uxplayExe)).ToList();
            var block = mine.FirstOrDefault(r => !r.Allow);
            if (block != null) return CheckResult.Ng(Advice, "受信を止める規則があります（" + block.Name + "）");
            var allow = mine.FirstOrDefault(r => r.Allow);
            if (allow == null) return CheckResult.Ng(Advice, "許可の規則がありません");
            return CheckResult.Ok("規則「" + allow.Name + "」");
        }

        private static bool SamePath(string ruleApp, string exe)
        {
            if (string.IsNullOrEmpty(ruleApp)) return false;
            try
            {
                var a = Path.GetFullPath(Environment.ExpandEnvironmentVariables(ruleApp));
                return string.Equals(a, Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return false;
            }
        }
    }

    // ------------------------------------------------------------------ D-04

    /// <summary>ネットワークアダプター 1 つ（D-04 で見る項目だけ）。</summary>
    public sealed class AdapterInfo
    {
        public AdapterInfo(string name, string description, NetworkInterfaceType type, bool up)
        {
            Name = name ?? "";
            Description = description ?? "";
            Type = type;
            IsUp = up;
        }

        public string Name { get; }
        public string Description { get; }
        public NetworkInterfaceType Type { get; }
        public bool IsUp { get; }
    }

    public sealed class VpnCheck : DiagnosticCheck
    {
        public const string Advice = "VPN を切ってからもう一度試してください";

        // 説明文でよく見る VPN の名前（内部設計 7 章: VPN、WireGuard、TAP など）
        private static readonly Regex VpnWords = new Regex(
            @"VPN|WireGuard|Wintun|TAP-|OpenVPN|Tailscale|ZeroTier|AnyConnect|GlobalProtect|Fortinet|SoftEther|NordLynx",
            RegexOptions.IgnoreCase);

        private readonly Func<IReadOnlyList<AdapterInfo>> _read;

        public VpnCheck(Func<IReadOnlyList<AdapterInfo>> read) : base("D-04", "VPN")
        {
            _read = read;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            return Evaluate(_read());
        }

        /// <summary>稼働中のアダプターに PPP か VPN らしい説明文があれば注意。</summary>
        public static CheckResult Evaluate(IReadOnlyList<AdapterInfo> adapters)
        {
            var vpn = adapters.FirstOrDefault(a => a.IsUp && (a.Type == NetworkInterfaceType.Ppp || VpnWords.IsMatch(a.Description) || VpnWords.IsMatch(a.Name)));
            return vpn == null ? CheckResult.Ok() : CheckResult.Warning(Advice, vpn.Name);
        }

        public static IReadOnlyList<AdapterInfo> ReadAdapters()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Select(n => new AdapterInfo(n.Name, n.Description, n.NetworkInterfaceType, n.OperationalStatus == OperationalStatus.Up))
                .ToList();
        }
    }

    // ------------------------------------------------------------------ D-05

    public sealed class MdnsCheck : DiagnosticCheck
    {
        public const string Advice = "ルーターの「端末間の通信を防ぐ」設定（AP アイソレーション）やゲスト Wi-Fi が原因のことがあります";
        public const string NotReceivingAdvice = "「開始」してから点検すると確認できます";
        private readonly Func<IReadOnlyList<string>> _browse;

        public MdnsCheck(Func<IReadOnlyList<string>> browse) : base("D-05", "受信名の公開（mDNS）")
        {
            _browse = browse;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            if (!context.IsReceiving) return CheckResult.Warning(NotReceivingAdvice, "受信していないため未確認");
            return Evaluate(_browse(), context.ReceiverName);
        }

        public static CheckResult Evaluate(IReadOnlyList<string> found, string receiverName)
        {
            return found.Any(n => string.Equals(n, receiverName, StringComparison.OrdinalIgnoreCase))
                ? CheckResult.Ok()
                : CheckResult.Ng(Advice, "受信名「" + receiverName + "」が見つかりません");
        }
    }

    // ------------------------------------------------------------------ D-06

    /// <summary>Windows が予約しているポートの範囲（netsh int ipv4 show excludedportrange）。</summary>
    public struct PortRange
    {
        public PortRange(string protocol, int start, int end)
        {
            Protocol = protocol;
            Start = start;
            End = end;
        }

        public string Protocol { get; }
        public int Start { get; }
        public int End { get; }
    }

    public sealed class PortCheck : DiagnosticCheck
    {
        public const string Advice = "他のミラーリングアプリを終了してください";
        public const string ReservedAdvice = "Windows の機能（Hyper-V など）がこの番号を予約しています。パソコンを再起動すると直ることがあります。直らなければ「結果をコピー」して開発者に送ってください";

        private readonly INetTables _tables;
        private readonly Func<int, string> _processName;
        private readonly Func<IReadOnlyList<PortRange>> _excluded;

        public PortCheck(INetTables tables, Func<int, string> processName, Func<IReadOnlyList<PortRange>> excluded)
            : base("D-06", "受信に使うポート")
        {
            _tables = tables;
            _processName = processName;
            _excluded = excluded;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            var conflicts = PortChecker.FindConflicts(_tables.GetTcpEntries(), _tables.GetUdpEntries(), context.EngineProcessId);
            IReadOnlyList<PortRange> excluded;
            try
            {
                excluded = _excluded();
            }
            catch (Exception ex) when (ex is IOException || ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
            {
                excluded = new PortRange[0];
            }
            return Evaluate(conflicts, excluded, _processName);
        }

        /// <summary>
        /// 他のプロセスが 38700〜38702 を使っていれば NG でプロセス名を出す。予約範囲に重なっても NG。
        /// UDP 5353 は Windows 自身（DNS クライアント）やブラウザーも常に使い、共有できるので見ない（PortChecker と同じ）。
        /// </summary>
        public static CheckResult Evaluate(IReadOnlyList<PortConflict> conflicts, IReadOnlyList<PortRange> excluded, Func<int, string> processName)
        {
            if (conflicts.Count > 0)
            {
                var users = conflicts.GroupBy(c => c.ProcessId)
                    .Select(g => (processName(g.Key) ?? "PID " + g.Key) + "（" + string.Join("・", g.Select(c => c.Protocol + " " + c.Port).Distinct()) + "）");
                return CheckResult.Ng(Advice, "使用中: " + string.Join("、", users));
            }
            var hit = excluded.Where(r => r.Start <= EngineArguments.BasePort + 2 && r.End >= EngineArguments.BasePort).ToList();
            if (hit.Count > 0)
            {
                return CheckResult.Ng(ReservedAdvice, "Windows が予約: " + string.Join("、", hit.Select(r => r.Protocol + " " + r.Start + "〜" + r.End)));
            }
            return CheckResult.Ok();
        }

        public static string ProcessName(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid)) return p.ProcessName + ".exe";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>netsh の表を TCP・UDP とも読む。</summary>
        public static IReadOnlyList<PortRange> ReadExcludedRanges()
        {
            var list = new List<PortRange>();
            foreach (var protocol in new[] { "tcp", "udp" })
            {
                var psi = new ProcessStartInfo("netsh", "int ipv4 show excludedportrange protocol=" + protocol)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                };
                using (var p = Process.Start(psi))
                {
                    var text = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    list.AddRange(ParseExcludedRanges(text, protocol.ToUpperInvariant()));
                }
            }
            return list;
        }

        /// <summary>行頭の「開始 終了」の数字 2 つを拾う（見出しは言語で変わるので数字の行だけ読む）。</summary>
        public static IEnumerable<PortRange> ParseExcludedRanges(string text, string protocol)
        {
            foreach (Match m in Regex.Matches(text ?? "", @"^\s*(\d+)\s+(\d+)", RegexOptions.Multiline))
            {
                yield return new PortRange(protocol, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            }
        }
    }

    // ------------------------------------------------------------------ D-07

    public sealed class EngineFilesCheck : DiagnosticCheck
    {
        public const string Advice = "MadoCast を入れ直してください。ウイルス対策ソフトが消した可能性があります";

        public EngineFilesCheck() : base("D-07", "受信エンジン")
        {
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            return Evaluate(context.Paths.EngineDirectory, context.Paths.ManifestFile);
        }

        /// <summary>manifest.json（ビルド時に作る、engine 内の全ファイルのパスとサイズ）とそろっているか。</summary>
        public static CheckResult Evaluate(string engineDirectory, string manifestFile)
        {
            if (!File.Exists(manifestFile)) return CheckResult.Ng(Advice, "一覧（manifest.json）が見つかりません");

            Manifest manifest;
            using (var stream = File.OpenRead(manifestFile))
            {
                try
                {
                    manifest = (Manifest)new DataContractJsonSerializer(typeof(Manifest)).ReadObject(stream);
                }
                catch (SerializationException)
                {
                    return CheckResult.Ng(Advice, "一覧（manifest.json）が読めません");
                }
            }
            if (manifest?.Files == null || manifest.Files.Count == 0) return CheckResult.Ng(Advice, "一覧（manifest.json）が空です");

            var missing = 0;
            var wrongSize = 0;
            foreach (var f in manifest.Files)
            {
                var path = Path.Combine(engineDirectory, (f.Path ?? "").Replace('/', Path.DirectorySeparatorChar));
                var info = new FileInfo(path);
                if (!info.Exists) missing++;
                else if (info.Length != f.Size) wrongSize++;
            }
            if (missing == 0 && wrongSize == 0) return CheckResult.Ok(manifest.Files.Count + " ファイル");
            var parts = new List<string>();
            if (missing > 0) parts.Add("欠け " + missing + " ファイル");
            if (wrongSize > 0) parts.Add("サイズ違い " + wrongSize + " ファイル");
            return CheckResult.Ng(Advice, string.Join("、", parts));
        }

        [DataContract]
        private sealed class Manifest
        {
            [DataMember(Name = "files")]
            public List<ManifestFile> Files { get; set; }
        }

        [DataContract]
        private sealed class ManifestFile
        {
            [DataMember(Name = "path")]
            public string Path { get; set; }

            [DataMember(Name = "size")]
            public long Size { get; set; }
        }
    }

    // ------------------------------------------------------------------ D-08

    public sealed class GraphicsCheck : DiagnosticCheck
    {
        public const string Advice = "この PC では d3d11 で動きます（そのままで問題なし）";
        private readonly IGraphicsSupport _graphics;

        public GraphicsCheck(IGraphicsSupport graphics) : base("D-08", "映像の出力方式")
        {
            _graphics = graphics;
        }

        protected override CheckResult Run(DiagnosticsContext context)
        {
            return _graphics.IsD3D12Available() ? CheckResult.Ok("d3d12") : CheckResult.Warning(Advice, "d3d11");
        }
    }
}
