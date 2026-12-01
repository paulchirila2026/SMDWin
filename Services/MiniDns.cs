using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    /// <summary>
    /// A very small DNS client (one question over UDP, RFC 1035) for the DNS page: the record types Windows has no API for
    /// (mail servers, name servers, text records…) and the same question asked to a chosen server, with its answer time.
    /// Read-only: it only asks; nothing is changed on the PC.
    /// </summary>
    public static class MiniDns
    {
        public enum RType : ushort { A = 1, NS = 2, CNAME = 5, PTR = 12, MX = 15, TXT = 16, AAAA = 28 }

        public sealed record Answer(RType Type, string Value, int Ttl);
        public sealed record Result(bool Ok, int Rcode, double Ms, List<Answer> Answers, string Error = "");

        public static async Task<Result> QueryAsync(string name, RType type, IPAddress server, int timeoutMs = 2000, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                ushort id = (ushort)Random.Shared.Next(1, 65535);
                byte[] q = BuildQuery(id, name, type);
                using var udp = new UdpClient(server.AddressFamily);
                udp.Connect(server, 53);
                await udp.SendAsync(q, ct).ConfigureAwait(false);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeoutMs);
                var resp = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);
                byte[] buf = resp.Buffer;
                // still cut (the TC bit): the same question over TCP, which has no size limit
                if (buf.Length > 2 && (buf[2] & 0x02) != 0)
                {
                    using var tcp = new TcpClient(server.AddressFamily);
                    await tcp.ConnectAsync(server, 53, cts.Token).ConfigureAwait(false);
                    var ns = tcp.GetStream();
                    await ns.WriteAsync(new byte[] { (byte)(q.Length >> 8), (byte)q.Length }, cts.Token).ConfigureAwait(false);
                    await ns.WriteAsync(q, cts.Token).ConfigureAwait(false);
                    var lenBuf = new byte[2];
                    await ns.ReadExactlyAsync(lenBuf, cts.Token).ConfigureAwait(false);
                    buf = new byte[lenBuf[0] << 8 | lenBuf[1]];
                    await ns.ReadExactlyAsync(buf, cts.Token).ConfigureAwait(false);
                }
                sw.Stop();
                var (rcode, answers) = Parse(buf, id);
                return new Result(rcode == 0, rcode, sw.Elapsed.TotalMilliseconds, answers);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Result(false, -1, sw.Elapsed.TotalMilliseconds, new(), "timeout"); }
            catch (Exception ex) when (ex is SocketException or FormatException or IndexOutOfRangeException or ArgumentException or System.IO.IOException or System.IO.EndOfStreamException)
            { return new Result(false, -1, sw.Elapsed.TotalMilliseconds, new(), ex.Message); }
        }

        /// <summary>The name to ask for the PTR record of an IPv4 address: 8.8.8.8 → 8.8.8.8.in-addr.arpa.</summary>
        public static string ReverseName(IPAddress ip) =>
            string.Join(".", ip.GetAddressBytes().Reverse().Select(b => b.ToString())) + ".in-addr.arpa";

        private static byte[] BuildQuery(ushort id, string name, RType type)
        {
            // recursion desired, 1 question, 1 additional record (EDNS0: answers up to 4096 bytes over UDP — long TXT lists
            // such as google.com's no longer come back cut at 512 bytes)
            var b = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 1 };
            foreach (var label in name.TrimEnd('.').Split('.'))
            {
                var bytes = Encoding.ASCII.GetBytes(new IdnMapping().GetAscii(label));
                if (bytes.Length is 0 or > 63) throw new FormatException("bad name");
                b.Add((byte)bytes.Length); b.AddRange(bytes);
            }
            b.Add(0);
            b.Add((byte)((ushort)type >> 8)); b.Add((byte)type); b.Add(0); b.Add(1);   // class IN
            b.AddRange(new byte[] { 0, 0, 41, 0x10, 0x00, 0, 0, 0, 0, 0, 0 });          // OPT: root name, type 41, size 4096, no options
            return b.ToArray();
        }

        private static (int Rcode, List<Answer> Answers) Parse(byte[] m, ushort id)
        {
            if (m.Length < 12 || (m[0] << 8 | m[1]) != id) throw new FormatException("bad reply");
            int rcode = m[3] & 0x0F;
            int qd = m[4] << 8 | m[5], an = m[6] << 8 | m[7];
            int pos = 12;
            for (int i = 0; i < qd; i++) { ReadName(m, ref pos); pos += 4; }
            var list = new List<Answer>();
            for (int i = 0; i < an && pos < m.Length; i++)
            {
                ReadName(m, ref pos);
                var type = (RType)(m[pos] << 8 | m[pos + 1]);
                int ttl = m[pos + 4] << 24 | m[pos + 5] << 16 | m[pos + 6] << 8 | m[pos + 7];
                int len = m[pos + 8] << 8 | m[pos + 9];
                pos += 10;
                int start = pos;
                string? val = type switch
                {
                    RType.A when len == 4 => new IPAddress(m.AsSpan(start, 4)).ToString(),
                    RType.AAAA when len == 16 => new IPAddress(m.AsSpan(start, 16)).ToString(),
                    RType.NS or RType.CNAME or RType.PTR => ReadNameAt(m, start),
                    RType.MX => $"{m[start] << 8 | m[start + 1]} {ReadNameAt(m, start + 2)}",
                    RType.TXT => ReadTxt(m, start, len),
                    _ => null,
                };
                if (val != null) list.Add(new Answer(type, val, ttl));
                pos = start + len;
            }
            return (rcode, list);
        }

        private static string ReadNameAt(byte[] m, int pos) { int p = pos; return ReadName(m, ref p); }

        private static string ReadName(byte[] m, ref int pos)
        {
            var parts = new List<string>();
            int p = pos; bool jumped = false; int guard = 0;
            while (guard++ < 128)
            {
                int len = m[p];
                if (len == 0) { p++; break; }
                if ((len & 0xC0) == 0xC0)
                {
                    int target = (len & 0x3F) << 8 | m[p + 1];
                    if (!jumped) pos = p + 2;
                    jumped = true; p = target; continue;
                }
                parts.Add(Encoding.ASCII.GetString(m, p + 1, len));
                p += len + 1;
            }
            if (!jumped) pos = p;
            return string.Join(".", parts);
        }

        private static string ReadTxt(byte[] m, int start, int len)
        {
            var sb = new StringBuilder();
            int p = start;
            while (p < start + len) { int l = m[p]; sb.Append(Encoding.UTF8.GetString(m, p + 1, Math.Min(l, start + len - p - 1))); p += l + 1; }
            return sb.ToString();
        }
    }
}
