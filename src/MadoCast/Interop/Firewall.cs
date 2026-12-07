using System;
using System.Collections.Generic;

namespace MadoCast.Interop
{
    /// <summary>Windows ファイアウォールの規則 1 件（D-03 で見る項目だけ）。</summary>
    internal sealed class FirewallRuleInfo
    {
        public string Name;
        public bool Enabled;
        public bool Inbound;
        public bool Allow;

        /// <summary>NET_FW_PROFILE2: 1 = ドメイン、2 = プライベート、4 = パブリック。すべては 0x7FFFFFFF。</summary>
        public int Profiles;

        public string ApplicationName;
    }

    /// <summary>
    /// COM の HNetCfg.FwPolicy2 から規則の一覧を読む（D-03）。読むだけなら管理者権限は要らない。
    /// 型付きの宣言を並べず、COM の遅延バインディングで必要なプロパティだけを読む。
    /// </summary>
    internal static class Firewall
    {
        private const int DirectionIn = 1;   // NET_FW_RULE_DIR_IN
        private const int ActionAllow = 1;   // NET_FW_ACTION_ALLOW

        public static IReadOnlyList<FirewallRuleInfo> ReadRules()
        {
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true);
            dynamic policy = Activator.CreateInstance(type);
            var list = new List<FirewallRuleInfo>();
            foreach (dynamic rule in policy.Rules)
            {
                list.Add(new FirewallRuleInfo
                {
                    Name = (string)rule.Name,
                    Enabled = (bool)rule.Enabled,
                    Inbound = (int)rule.Direction == DirectionIn,
                    Allow = (int)rule.Action == ActionAllow,
                    Profiles = (int)rule.Profiles,
                    ApplicationName = (string)rule.ApplicationName,
                });
            }
            return list;
        }
    }
}
