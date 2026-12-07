using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MadoCast.Services.Diagnostics
{
    /// <summary>
    /// D-05 受信名の公開: _airplay._tcp.local を mDNS で問い合わせ、返ってきた受信名を集める。
    /// 5353 番は uxplay.exe や Windows も使うので自分では待ち受けず、一時ポートから問い合わせて
    /// 「レガシーユニキャスト」（問い合わせ元のポートへの直接の返事、RFC 6762 6.7）を受け取る。
    /// </summary>
    public static class MdnsQuery
    {
        public const string AirPlayService = "_airplay._tcp.local";
        private static readonly IPEndPoint MulticastV4 = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);

        /// <summary>見つかった受信名（インスタンス名）。返事が無ければ空。</summary>
        public static IReadOnlyList<string> Browse(TimeSpan wait)
        {
            var names = new List<string>();
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
                var query = BuildPtrQuery(AirPlayService, 0x4D43);
                udp.Send(query, query.Length, MulticastV4);

                var deadline = DateTime.UtcNow + wait;
                while (true)
                {
                    var left = deadline - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) break;
                    udp.Client.ReceiveTimeout = Math.Max(1, (int)left.TotalMilliseconds);
                    byte[] packet;
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        packet = udp.Receive(ref from);
                    }
                    catch (SocketException)
                    {
                        break;  // 時間切れ
                    }
                    foreach (var name in ParsePtrInstances(packet, AirPlayService))
                    {
                        if (!names.Contains(name)) names.Add(name);
                    }
                }
            }
            return names;
        }

        /// <summary>PTR の問い合わせを 1 つ作る。</summary>
        public static byte[] BuildPtrQuery(string name, ushort id)
        {
            var b = new List<byte>
            {
                (byte)(id >> 8), (byte)id,  // ID（レガシーユニキャストは返事に同じ ID が付く）
                0, 0,                       // フラグ: 標準の問い合わせ
                0, 1, 0, 0, 0, 0, 0, 0,     // 質問 1 件
            };
            WriteName(b, name);
            b.AddRange(new byte[] { 0, 12, 0, 1 });  // PTR、IN
            return b.ToArray();
        }

        /// <summary>
        /// 返事から service の PTR を拾い、指す先の名前の先頭ラベル（受信名）を返す。
        /// 壊れたパケットは読めたところまで（例外にしない）。
        /// </summary>
        public static IReadOnlyList<string> ParsePtrInstances(byte[] packet, string service)
        {
            var result = new List<string>();
            try
            {
                if (packet == null || packet.Length < 12) return result;
                if ((packet[2] & 0x80) == 0) return result;  // 返事ではない（ほかの問い合わせ）
                int qd = (packet[4] << 8) | packet[5];
                int records = ((packet[6] << 8) | packet[7]) + ((packet[8] << 8) | packet[9]) + ((packet[10] << 8) | packet[11]);
                var pos = 12;
                for (var i = 0; i < qd; i++)
                {
                    ReadName(packet, ref pos);
                    pos += 4;
                }
                for (var i = 0; i < records && pos < packet.Length; i++)
                {
                    var owner = ReadName(packet, ref pos);
                    int type = (packet[pos] << 8) | packet[pos + 1];
                    int length = (packet[pos + 8] << 8) | packet[pos + 9];
                    pos += 10;
                    var dataStart = pos;
                    if (type == 12 && string.Equals(owner, service, StringComparison.OrdinalIgnoreCase))
                    {
                        var p = dataStart;
                        var labels = ReadLabels(packet, ref p);
                        if (labels.Count > 0) result.Add(labels[0]);
                    }
                    pos = dataStart + length;
                }
            }
            catch (Exception ex) when (ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException)
            {
                // 途中で切れたパケット。読めたところまでを返す
            }
            return result;
        }

        private static void WriteName(List<byte> b, string name)
        {
            foreach (var label in name.Split('.'))
            {
                var bytes = Encoding.UTF8.GetBytes(label);
                b.Add((byte)bytes.Length);
                b.AddRange(bytes);
            }
            b.Add(0);
        }

        private static string ReadName(byte[] p, ref int pos)
        {
            return string.Join(".", ReadLabels(p, ref pos));
        }

        /// <summary>名前を読む（圧縮の参照もたどる）。ラベルは UTF-8（受信名に空白が入りうる）。</summary>
        private static List<string> ReadLabels(byte[] p, ref int pos)
        {
            var labels = new List<string>();
            var jumped = false;
            var cursor = pos;
            for (var guard = 0; guard < 64; guard++)
            {
                int len = p[cursor];
                if (len == 0)
                {
                    cursor++;
                    break;
                }
                if ((len & 0xC0) == 0xC0)
                {
                    var target = ((len & 0x3F) << 8) | p[cursor + 1];
                    if (!jumped) pos = cursor + 2;
                    jumped = true;
                    cursor = target;
                    continue;
                }
                labels.Add(Encoding.UTF8.GetString(p, cursor + 1, len));
                cursor += 1 + len;
            }
            if (!jumped) pos = cursor;
            return labels;
        }
    }
}
