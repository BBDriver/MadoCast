using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using MadoCast.Engine;
using MadoCast.Interop;
using MadoCast.Services;
using MadoCast.Services.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MadoCast.Tests.Services
{
    /// <summary>接続診断 D-01〜D-08 の判定（外部設計 7 章、内部設計 7 章）。OS から読む部分は偽の値を渡す。</summary>
    [TestClass]
    public class DiagnosticsChecksTests
    {
        private const string Uxplay = @"C:\Program Files\MadoCast\engine\bin\uxplay.exe";

        private static NetworkSnapshot Net(bool lan, params NetworkInfo[] nets)
        {
            return new NetworkSnapshot(lan, nets);
        }

        // ------------------------------------------------ D-01・D-02

        [TestMethod]
        public void D01_NoLan_IsNg()
        {
            var r = NetworkConnectionCheck.Evaluate(Net(false));
            Assert.AreEqual(CheckStatus.Ng, r.Status);
            Assert.AreEqual("Wi-Fi に接続してからもう一度点検してください", r.Advice);
            Assert.AreEqual(CheckStatus.Ok, NetworkConnectionCheck.Evaluate(Net(true)).Status);
        }

        [TestMethod]
        public void D02_PublicIsNgWithNetworkName()
        {
            var r = NetworkCategoryCheck.Evaluate(Net(true, new NetworkInfo("home-5G", NetworkCategory.Public)));

            Assert.AreEqual(CheckStatus.Ng, r.Status);
            Assert.AreEqual("パブリック（home-5G）", r.Detail, "ネットワーク名も出す（内部設計 7 章）");
            StringAssert.StartsWith(r.Advice, "「パブリック」では iPhone から見えません。");
        }

        [TestMethod]
        public void D02_PrivateAndDomainAreOk()
        {
            var r = NetworkCategoryCheck.Evaluate(Net(true, new NetworkInfo("home", NetworkCategory.Private), new NetworkInfo("corp", NetworkCategory.Domain)));

            Assert.AreEqual(CheckStatus.Ok, r.Status);
            Assert.AreEqual("プライベート（home）、ドメイン（corp）", r.Detail);
        }

        [TestMethod]
        public void D02_UnreadableIsWarning()
        {
            var r = NetworkCategoryCheck.Evaluate(new NetworkSnapshot(true, null));
            Assert.AreEqual(CheckStatus.Warning, r.Status);
            Assert.AreEqual("確認できませんでした", r.Detail);
        }

        [TestMethod]
        public void D02_HasOpenSettingsButton()
        {
            Assert.AreEqual("設定を開く", new NetworkCategoryCheck(() => Net(true)).ActionText);
        }

        // ------------------------------------------------ D-03

        private static FirewallRuleInfo Rule(string name, bool allow = true, int profiles = 2, string app = Uxplay, bool enabled = true, bool inbound = true)
        {
            return new FirewallRuleInfo { Name = name, Allow = allow, Profiles = profiles, ApplicationName = app, Enabled = enabled, Inbound = inbound };
        }

        [TestMethod]
        public void D03_InstallerRuleIsOk()
        {
            var r = FirewallCheck.Evaluate(new[] { Rule("MadoCast") }, Uxplay);
            Assert.AreEqual(CheckStatus.Ok, r.Status);
            Assert.AreEqual("規則「MadoCast」", r.Detail);
        }

        [TestMethod]
        public void D03_ZipRuleFromWindowsPromptIsOk()
        {
            // Windows の確認画面で作られる規則は名前が exe 名、パスは小文字のことがある
            var r = FirewallCheck.Evaluate(new[] { Rule("uxplay", profiles: 0x7FFFFFFF, app: Uxplay.ToLowerInvariant()) }, Uxplay);
            Assert.AreEqual(CheckStatus.Ok, r.Status);
        }

        [TestMethod]
        public void D03_NoMatchingRuleIsNg()
        {
            var rules = new[]
            {
                Rule("other app", app: @"C:\other\uxplay.exe"),
                Rule("public only", profiles: 4),
                Rule("disabled", enabled: false),
                Rule("outbound", inbound: false),
            };

            var r = FirewallCheck.Evaluate(rules, Uxplay);

            Assert.AreEqual(CheckStatus.Ng, r.Status);
            Assert.AreEqual("許可の規則がありません", r.Detail);
            StringAssert.StartsWith(r.Advice, "インストーラーをもう一度実行するか");
        }

        [TestMethod]
        public void D03_BlockRuleWinsOverAllow()
        {
            // Windows の確認で「キャンセル」すると受信を止める規則ができ、許可より優先される
            var r = FirewallCheck.Evaluate(new[] { Rule("MadoCast"), Rule("uxplay", allow: false) }, Uxplay);
            Assert.AreEqual(CheckStatus.Ng, r.Status);
            Assert.AreEqual("受信を止める規則があります（uxplay）", r.Detail);
        }

        [TestMethod]
        public void D03_EnvironmentVariablesInRulePathAreExpanded()
        {
            var pf = Environment.GetEnvironmentVariable("ProgramFiles");
            var exe = Path.Combine(pf, @"MadoCast\engine\bin\uxplay.exe");
            var r = FirewallCheck.Evaluate(new[] { Rule("MadoCast", app: @"%ProgramFiles%\MadoCast\engine\bin\uxplay.exe") }, exe);
            Assert.AreEqual(CheckStatus.Ok, r.Status);
        }

        // ------------------------------------------------ D-04

        [TestMethod]
        public void D04_VpnAdapterIsWarning()
        {
            var adapters = new[]
            {
                new AdapterInfo("Wi-Fi", "Intel Wi-Fi 6E", NetworkInterfaceType.Wireless80211, true),
                new AdapterInfo("wg0", "WireGuard Tunnel", NetworkInterfaceType.Unknown, true),
            };

            var r = VpnCheck.Evaluate(adapters);

            Assert.AreEqual(CheckStatus.Warning, r.Status);
            Assert.AreEqual("wg0", r.Detail);
            Assert.AreEqual("VPN を切ってからもう一度試してください", r.Advice);
        }

        [TestMethod]
        public void D04_PppIsWarning_DownAdapterIsIgnored()
        {
            Assert.AreEqual(CheckStatus.Warning, VpnCheck.Evaluate(new[] { new AdapterInfo("dial", "x", NetworkInterfaceType.Ppp, true) }).Status);
            Assert.AreEqual(CheckStatus.Ok, VpnCheck.Evaluate(new[] { new AdapterInfo("vpn", "OpenVPN TAP-Windows6", NetworkInterfaceType.Ethernet, false) }).Status);
            Assert.AreEqual(CheckStatus.Ok, VpnCheck.Evaluate(new[] { new AdapterInfo("Ethernet", "Realtek", NetworkInterfaceType.Ethernet, true) }).Status);
        }

        // ------------------------------------------------ D-05

        [TestMethod]
        public void D05_NotReceiving_IsWarningWithoutQuery()
        {
            var queried = false;
            var check = new MdnsCheck(() =>
            {
                queried = true;
                return new string[0];
            });

            var r = check.RunAsync(new DiagnosticsContext { IsReceiving = false, ReceiverName = "MadoCast" }).Result;

            Assert.AreEqual(CheckStatus.Warning, r.Status);
            Assert.AreEqual("「開始」してから点検すると確認できます", r.Advice);
            Assert.IsFalse(queried);
        }

        [TestMethod]
        public void D05_FoundIsOk_MissingIsNg()
        {
            Assert.AreEqual(CheckStatus.Ok, MdnsCheck.Evaluate(new[] { "Apple TV", "madocast" }, "MadoCast").Status);
            var ng = MdnsCheck.Evaluate(new[] { "Apple TV" }, "MadoCast");
            Assert.AreEqual(CheckStatus.Ng, ng.Status);
            StringAssert.Contains(ng.Advice, "AP アイソレーション");
        }

        [TestMethod]
        public void Mdns_QueryIsStandardPtrQuestion()
        {
            var q = MdnsQuery.BuildPtrQuery("_airplay._tcp.local", 0x1234);

            CollectionAssert.AreEqual(new byte[] { 0x12, 0x34, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 }, q.Take(12).ToArray());
            Assert.AreEqual(8, q[12], "最初のラベル _airplay の長さ");
            CollectionAssert.AreEqual(new byte[] { 0, 0, 12, 0, 1 }, q.Skip(q.Length - 5).ToArray(), "名前の終わり、PTR、IN");
        }

        [TestMethod]
        public void Mdns_ParsesPtrWithCompressionAndSpaces()
        {
            var packet = BuildResponse("_airplay._tcp.local", "Living PC");

            CollectionAssert.AreEqual(new[] { "Living PC" }, MdnsQuery.ParsePtrInstances(packet, "_airplay._tcp.local").ToArray());
        }

        [TestMethod]
        public void Mdns_IgnoresOtherServicesQueriesAndBrokenPackets()
        {
            Assert.AreEqual(0, MdnsQuery.ParsePtrInstances(BuildResponse("_raop._tcp.local", "x@MadoCast"), "_airplay._tcp.local").Count);
            Assert.AreEqual(0, MdnsQuery.ParsePtrInstances(MdnsQuery.BuildPtrQuery("_airplay._tcp.local", 1), "_airplay._tcp.local").Count, "問い合わせは返事ではない");
            var broken = BuildResponse("_airplay._tcp.local", "MadoCast").Take(30).ToArray();
            Assert.AreEqual(0, MdnsQuery.ParsePtrInstances(broken, "_airplay._tcp.local").Count);
            Assert.AreEqual(0, MdnsQuery.ParsePtrInstances(null, "_airplay._tcp.local").Count);
        }

        /// <summary>質問 1・回答 1 の返事。回答の名前は質問への圧縮参照、PTR の中身は「インスタンス名 + 参照」。</summary>
        private static byte[] BuildResponse(string service, string instance)
        {
            var b = new List<byte> { 0x12, 0x34, 0x84, 0x00, 0, 1, 0, 1, 0, 0, 0, 0 };
            foreach (var label in service.Split('.'))
            {
                var bytes = Encoding.UTF8.GetBytes(label);
                b.Add((byte)bytes.Length);
                b.AddRange(bytes);
            }
            b.Add(0);
            b.AddRange(new byte[] { 0, 12, 0, 1 });
            b.AddRange(new byte[] { 0xC0, 12, 0, 12, 0, 1, 0, 0, 0x11, 0x94 });  // 名前 = 12 番地、PTR、IN、TTL
            var inst = Encoding.UTF8.GetBytes(instance);
            var rdata = new List<byte> { (byte)inst.Length };
            rdata.AddRange(inst);
            rdata.AddRange(new byte[] { 0xC0, 12 });
            b.Add((byte)(rdata.Count >> 8));
            b.Add((byte)rdata.Count);
            b.AddRange(rdata);
            return b.ToArray();
        }

        // ------------------------------------------------ D-06

        [TestMethod]
        public void D06_OtherProcessIsNgWithName()
        {
            var conflicts = new[] { new PortConflict("TCP", 38701, 4242), new PortConflict("UDP", 38702, 4242) };

            var r = PortCheck.Evaluate(conflicts, new PortRange[0], pid => pid == 4242 ? "LonelyScreen.exe" : null);

            Assert.AreEqual(CheckStatus.Ng, r.Status);
            Assert.AreEqual("使用中: LonelyScreen.exe（TCP 38701・UDP 38702）", r.Detail);
            Assert.AreEqual("他のミラーリングアプリを終了してください", r.Advice);
        }

        [TestMethod]
        public void D06_ReservedRangeIsNg()
        {
            var r = PortCheck.Evaluate(new PortConflict[0], new[] { new PortRange("TCP", 50000, 50059), new PortRange("TCP", 38690, 38789) }, _ => null);

            Assert.AreEqual(CheckStatus.Ng, r.Status);
            Assert.AreEqual("Windows が予約: TCP 38690〜38789", r.Detail);
        }

        [TestMethod]
        public void D06_FreeIsOk()
        {
            Assert.AreEqual(CheckStatus.Ok, PortCheck.Evaluate(new PortConflict[0], new[] { new PortRange("UDP", 38703, 38800) }, _ => null).Status);
        }

        [TestMethod]
        public void D06_OwnEngineIsNotAConflict()
        {
            var tables = new MadoCast.Tests.Engine.FakeNetTables();
            tables.Tcp.Add(new TcpEntry(5000, MadoCast.Engine.TcpState.Listen, System.Net.IPAddress.Any, 38701, System.Net.IPAddress.Any, 0));
            var check = new PortCheck(tables, _ => "uxplay.exe", () => new PortRange[0]);

            Assert.AreEqual(CheckStatus.Ok, check.RunAsync(new DiagnosticsContext { EngineProcessId = 5000 }).Result.Status);
            Assert.AreEqual(CheckStatus.Ng, check.RunAsync(new DiagnosticsContext { EngineProcessId = null }).Result.Status);
        }

        [TestMethod]
        public void D06_ParsesNetshTableInAnyLanguage()
        {
            const string ja = "\r\nプロトコル tcp ポート除外範囲\r\n\r\n開始ポート    終了ポート\r\n----------    --------\r\n      5357        5357\r\n     50000       50059     *\r\n\r\n* - 管理されたポートの除外。\r\n";

            var ranges = PortCheck.ParseExcludedRanges(ja, "TCP").ToList();

            Assert.AreEqual(2, ranges.Count);
            Assert.AreEqual(50000, ranges[1].Start);
            Assert.AreEqual(50059, ranges[1].End);
            Assert.AreEqual("TCP", ranges[1].Protocol);
        }

        // ------------------------------------------------ D-07

        [TestMethod]
        public void D07_ManifestMatchesFiles()
        {
            using (var dir = new TempEngine())
            {
                dir.Write("bin/uxplay.exe", 10);
                dir.Write("lib/gstreamer-1.0/libgstapp.dll", 20);
                dir.Manifest(("bin/uxplay.exe", 10), ("lib/gstreamer-1.0/libgstapp.dll", 20));

                var r = EngineFilesCheck.Evaluate(dir.Path, dir.ManifestPath);

                Assert.AreEqual(CheckStatus.Ok, r.Status);
                Assert.AreEqual("2 ファイル", r.Detail);
            }
        }

        [TestMethod]
        public void D07_MissingAndWrongSizeAreNg()
        {
            using (var dir = new TempEngine())
            {
                dir.Write("bin/uxplay.exe", 9);
                dir.Manifest(("bin/uxplay.exe", 10), ("bin/libglib-2.0-0.dll", 5), ("bin/libintl-8.dll", 5));

                var r = EngineFilesCheck.Evaluate(dir.Path, dir.ManifestPath);

                Assert.AreEqual(CheckStatus.Ng, r.Status);
                Assert.AreEqual("欠け 2 ファイル、サイズ違い 1 ファイル", r.Detail);
                StringAssert.Contains(r.Advice, "ウイルス対策ソフト");
            }
        }

        [TestMethod]
        public void D07_NoOrBrokenManifestIsNg()
        {
            using (var dir = new TempEngine())
            {
                Assert.AreEqual("一覧（manifest.json）が見つかりません", EngineFilesCheck.Evaluate(dir.Path, dir.ManifestPath).Detail);
                File.WriteAllText(dir.ManifestPath, "{ broken");
                Assert.AreEqual("一覧（manifest.json）が読めません", EngineFilesCheck.Evaluate(dir.Path, dir.ManifestPath).Detail);
            }
        }

        // ------------------------------------------------ D-08

        [TestMethod]
        public void D08_D3D11OnlyIsWarning()
        {
            var g = new MadoCast.Tests.Engine.FakeGraphics { D3D12 = false };
            var r = new GraphicsCheck(g).RunAsync(new DiagnosticsContext()).Result;

            Assert.AreEqual(CheckStatus.Warning, r.Status);
            Assert.AreEqual("この PC では d3d11 で動きます（そのままで問題なし）", r.Advice);
            g.D3D12 = true;
            Assert.AreEqual(CheckStatus.Ok, new GraphicsCheck(g).RunAsync(new DiagnosticsContext()).Result.Status);
        }

        [TestMethod]
        public void AllEightChecksInDesignOrder()
        {
            var checks = Checks.CreateAll(new MadoCast.Tests.Engine.FakeGraphics(), new MadoCast.Tests.Engine.FakeNetTables(), null);

            CollectionAssert.AreEqual(new[] { "D-01", "D-02", "D-03", "D-04", "D-05", "D-06", "D-07", "D-08" }, checks.Select(c => c.Id).ToArray());
        }

        private sealed class TempEngine : IDisposable
        {
            public TempEngine()
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MadoCast.Tests.Engine." + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public string ManifestPath
            {
                get { return System.IO.Path.Combine(Path, "manifest.json"); }
            }

            public void Write(string relative, int size)
            {
                var full = System.IO.Path.Combine(Path, relative.Replace('/', '\\'));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
                File.WriteAllBytes(full, new byte[size]);
            }

            public void Manifest(params (string path, int size)[] files)
            {
                var items = string.Join(",", files.Select(f => "{\"path\":\"" + f.path + "\",\"size\":" + f.size + "}"));
                File.WriteAllText(ManifestPath, "{\"uxplayCommit\":\"x\",\"files\":[" + items + "]}");
            }

            public void Dispose()
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
