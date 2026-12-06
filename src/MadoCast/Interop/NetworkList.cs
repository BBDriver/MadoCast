using System;
using System.Collections.Generic;

namespace MadoCast.Interop
{
    /// <summary>
    /// Network List Manager（COM）。つながっているネットワークの名前と種類（パブリック / プライベート / ドメイン）を読む。
    /// 型付きの宣言を並べず、COM の遅延バインディングで必要な 2 つのメソッドだけを呼ぶ。
    /// </summary>
    internal static class NetworkList
    {
        private static readonly Guid ManagerClsid = new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
        private const int EnumConnected = 0x01;  // NLM_ENUM_NETWORK_CONNECTED

        /// <summary>NLM_NETWORK_CATEGORY: 0 = パブリック、1 = プライベート、2 = ドメイン。</summary>
        public static IReadOnlyList<KeyValuePair<string, int>> GetConnectedNetworks()
        {
            var type = Type.GetTypeFromCLSID(ManagerClsid, true);
            dynamic manager = Activator.CreateInstance(type);
            var list = new List<KeyValuePair<string, int>>();
            foreach (dynamic network in manager.GetNetworks(EnumConnected))
            {
                list.Add(new KeyValuePair<string, int>((string)network.GetName(), (int)network.GetCategory()));
            }
            return list;
        }
    }
}
