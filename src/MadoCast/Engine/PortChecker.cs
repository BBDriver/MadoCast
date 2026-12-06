using System.Collections.Generic;
using System.Linq;

namespace MadoCast.Engine
{
    public struct PortConflict
    {
        public PortConflict(string protocol, int port, int processId)
        {
            Protocol = protocol;
            Port = port;
            ProcessId = processId;
        }

        /// <summary>"TCP" か "UDP"。</summary>
        public string Protocol { get; }
        public int Port { get; }
        public int ProcessId { get; }

        public override string ToString()
        {
            return Protocol + " " + Port + " (PID " + ProcessId + ")";
        }
    }

    /// <summary>
    /// 受信に使うポート 38700〜38702 を他のプロセスが使っていないか調べる（M-E02、D-06）。
    /// uxplay.exe はポートが使用中でもエラーを出さずに起動してしまうため、起動前にここで止める（製造前の検証 2026-12-07）。
    /// </summary>
    public static class PortChecker
    {
        /// <param name="ownProcessId">自分の uxplay.exe の PID（動いていれば）。この持ち主は衝突に数えない。</param>
        public static IReadOnlyList<PortConflict> FindConflicts(IEnumerable<TcpEntry> tcp, IEnumerable<UdpEntry> udp, int? ownProcessId)
        {
            var conflicts = new List<PortConflict>();

            // TCP は待ち受けだけを見る。TIME_WAIT などの持ち主の無い行（PID 0）は数えない
            conflicts.AddRange(tcp
                .Where(e => e.State == TcpState.Listen && IsOther(e.ProcessId, ownProcessId) && ConnectionTracker.IsEnginePort(e.LocalPort))
                .Select(e => new PortConflict("TCP", e.LocalPort, e.ProcessId)));

            // UDP 5353（mDNS）は Windows や Chrome とも共有できるので衝突に数えない
            conflicts.AddRange(udp
                .Where(e => IsOther(e.ProcessId, ownProcessId) && ConnectionTracker.IsEnginePort(e.LocalPort))
                .Select(e => new PortConflict("UDP", e.LocalPort, e.ProcessId)));

            return conflicts
                .GroupBy(c => new { c.Protocol, c.Port, c.ProcessId })
                .Select(g => g.First())
                .OrderBy(c => c.Protocol).ThenBy(c => c.Port)
                .ToList();
        }

        private static bool IsOther(int processId, int? own)
        {
            return processId != 0 && processId != own;
        }
    }
}
