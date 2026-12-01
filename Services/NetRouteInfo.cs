using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    /// <summary>
    /// Plain-language facts about the addresses on a network route (Traceroute, DNS): which part of the path an address
    /// belongs to (your router, your provider's network, the internet), well-known servers, and an approximate place for the
    /// map. Offline: the private address ranges, the airport code many big routers carry in their name (fra = Frankfurt), and
    /// the country from the bundled DB-IP table (its centre). Online, only after the user agrees: the owner and the city from
    /// ipinfo.io (one HTTPS request per public address, cached for the session).
    /// </summary>
    public static class NetRouteInfo
    {
        public static bool IsPrivate(IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            if (b.Length != 4) return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || IPAddress.IsLoopback(ip);
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254) || b[0] == 127;
        }

        /// <summary>100.64.0.0/10 — addresses providers use inside their own network (shared by many customers).</summary>
        public static bool IsCarrierNat(IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            return b.Length == 4 && b[0] == 100 && b[1] >= 64 && b[1] <= 127;
        }

        /// <summary>Public servers most people recognise.</summary>
        public static string? WellKnown(string ip) => ip switch
        {
            "8.8.8.8" or "8.8.4.4" => "Google Public DNS",
            "1.1.1.1" or "1.0.0.1" => "Cloudflare DNS",
            "9.9.9.9" or "149.112.112.112" => "Quad9 DNS",
            "208.67.222.222" or "208.67.220.220" => "OpenDNS (Cisco)",
            "94.140.14.14" or "94.140.15.15" => "AdGuard DNS",
            _ => null,
        };

        // ── places ────────────────────────────────────────────────────────────────────────────────────────────────
        public readonly record struct Place(double Lat, double Lon, string Label, bool Precise);

        private static readonly Dictionary<string, (string City, double Lat, double Lon)> Airports = new(StringComparer.OrdinalIgnoreCase)
        {
            ["otp"]=("București",44.43,26.10), ["buh"]=("București",44.43,26.10), ["clj"]=("Cluj-Napoca",46.77,23.59), ["ias"]=("Iași",47.16,27.59), ["tsr"]=("Timișoara",45.75,21.23),
            ["bud"]=("Budapest",47.50,19.04), ["sof"]=("Sofia",42.70,23.32), ["beg"]=("Belgrade",44.79,20.45), ["vie"]=("Vienna",48.21,16.37), ["prg"]=("Prague",50.08,14.44),
            ["waw"]=("Warsaw",52.23,21.01), ["ber"]=("Berlin",52.52,13.40), ["txl"]=("Berlin",52.52,13.40), ["fra"]=("Frankfurt",50.11,8.68), ["muc"]=("Munich",48.14,11.58),
            ["ham"]=("Hamburg",53.55,9.99), ["dus"]=("Düsseldorf",51.23,6.78), ["ams"]=("Amsterdam",52.37,4.90), ["bru"]=("Brussels",50.85,4.35), ["lhr"]=("London",51.51,-0.13),
            ["lon"]=("London",51.51,-0.13), ["man"]=("Manchester",53.48,-2.24), ["dub"]=("Dublin",53.35,-6.26), ["cdg"]=("Paris",48.86,2.35), ["par"]=("Paris",48.86,2.35),
            ["mrs"]=("Marseille",43.30,5.37), ["mad"]=("Madrid",40.42,-3.70), ["bcn"]=("Barcelona",41.39,2.17), ["lis"]=("Lisbon",38.72,-9.14), ["mil"]=("Milan",45.46,9.19),
            ["mxp"]=("Milan",45.46,9.19), ["lin"]=("Milan",45.46,9.19), ["fco"]=("Rome",41.90,12.50), ["zrh"]=("Zurich",47.38,8.54), ["gva"]=("Geneva",46.20,6.14),
            ["cph"]=("Copenhagen",55.68,12.57), ["arn"]=("Stockholm",59.33,18.07), ["sto"]=("Stockholm",59.33,18.07), ["osl"]=("Oslo",59.91,10.75), ["hel"]=("Helsinki",60.17,24.94),
            ["ath"]=("Athens",37.98,23.73), ["ist"]=("Istanbul",41.01,28.98), ["kbp"]=("Kyiv",50.45,30.52), ["iev"]=("Kyiv",50.45,30.52), ["kiv"]=("Chișinău",47.01,28.86),
            ["rix"]=("Riga",56.95,24.11), ["tll"]=("Tallinn",59.44,24.75), ["vno"]=("Vilnius",54.69,25.28), ["zag"]=("Zagreb",45.81,15.98), ["lju"]=("Ljubljana",46.06,14.51),
            ["mow"]=("Moscow",55.76,37.62), ["svo"]=("Moscow",55.76,37.62), ["dme"]=("Moscow",55.76,37.62), ["led"]=("St Petersburg",59.93,30.34), ["tlv"]=("Tel Aviv",32.09,34.78),
            ["dxb"]=("Dubai",25.20,55.27), ["jfk"]=("New York",40.71,-74.01), ["nyc"]=("New York",40.71,-74.01), ["lga"]=("New York",40.71,-74.01), ["ewr"]=("Newark",40.74,-74.17),
            ["iad"]=("Washington",38.95,-77.45), ["was"]=("Washington",38.90,-77.04), ["atl"]=("Atlanta",33.75,-84.39), ["mia"]=("Miami",25.76,-80.19), ["ord"]=("Chicago",41.88,-87.63),
            ["chi"]=("Chicago",41.88,-87.63), ["dfw"]=("Dallas",32.78,-96.80), ["den"]=("Denver",39.74,-104.99), ["lax"]=("Los Angeles",34.05,-118.24), ["sjc"]=("San Jose",37.34,-121.89),
            ["sfo"]=("San Francisco",37.77,-122.42), ["sea"]=("Seattle",47.61,-122.33), ["yyz"]=("Toronto",43.65,-79.38), ["gru"]=("São Paulo",-23.55,-46.63), ["sin"]=("Singapore",1.35,103.82),
            ["hkg"]=("Hong Kong",22.32,114.17), ["nrt"]=("Tokyo",35.68,139.69), ["tyo"]=("Tokyo",35.68,139.69), ["icn"]=("Seoul",37.57,126.98), ["bom"]=("Mumbai",19.08,72.88),
            ["syd"]=("Sydney",-33.87,151.21), ["jnb"]=("Johannesburg",-26.20,28.05),
        };

        private const string CentroidData = "AD:42.5,1.5;AE:24.3,54.5;AF:34.9,67.8;AL:41.3,20.1;AM:40.0,45.2;AO:-11.1,17.5;AQ:-73.0,-3.4;AR:-36.8,-65.0;AT:47.6,13.5;AU:-23.8,133.2;AZ:40.3,47.4;BA:44.2,18.0;BB:13.2,-59.5;BD:23.3,90.6;BE:50.6,4.5;BF:12.1,-1.7;BG:42.8,24.8;BH:26.0,50.5;BI:-3.3,29.9;BJ:9.9,2.3;BN:4.7,114.9;BO:-16.6,-64.1;BR:-9.6,-57.1;BS:24.5,-77.9;BT:27.5,90.5;BW:-22.3,24.4;BY:53.4,28.1;BZ:17.4,-88.6;CA:56.0,-100.0;CD:-3.8,23.0;CF:6.3,20.6;CG:-1.0,14.8;CH:46.8,8.3;CI:7.9,-6.3;CL:-37.7,-71.3;CM:6.7,13.1;CN:37.1,104.9;CO:4.5,-72.8;CR:9.8,-84.2;CU:21.7,-79.7;CY:35.0,33.3;CZ:49.7,15.9;DE:51.0,10.4;DJ:11.8,42.6;DK:56.0,10.0;DO:18.8,-70.5;DZ:29.5,3.0;EC:-1.6,-78.8;EE:58.5,25.9;EG:28.1,31.5;EH:24.6,-12.2;ER:14.7,39.8;ES:40.3,-4.4;ET:9.0,39.2;FI:65.5,25.7;FJ:-16.4,16.0;FK:-51.7,-59.6;FR:46.6,2.4;GA:-0.3,11.8;GB:53.0,-1.5;GE:42.1,43.5;GG:49.5,-2.6;GH:8.1,-1.0;GI:36.1,-5.4;GL:74.1,-41.0;GM:13.5,-15.4;GN:10.4,-11.0;GQ:1.6,10.1;GR:39.9,23.2;GT:15.5,-90.1;GW:12.0,-15.1;GY:4.6,-58.9;HK:22.3,114.2;HN:14.7,-86.4;HR:44.8,16.5;HT:18.8,-72.7;HU:47.4,19.1;ID:0.1,113.9;IE:53.6,-7.7;IL:32.0,35.2;IM:54.2,-4.5;IN:24.1,83.6;IQ:33.3,44.5;IR:33.6,53.2;IS:65.3,-19.3;IT:43.2,12.5;JE:49.2,-2.1;JM:18.2,-77.3;JO:31.2,36.6;JP:35.7,136.0;KE:1.2,37.8;KG:41.3,74.1;KH:12.7,105.0;KP:39.9,127.3;KR:36.8,127.5;KW:29.2,47.7;KZ:47.1,65.1;LA:18.4,103.5;LB:33.8,35.8;LI:47.2,9.5;LK:7.6,80.9;LR:6.7,-9.2;LS:-29.6,28.4;LT:55.1,23.7;LU:49.7,6.0;LV:56.8,25.0;LY:28.3,16.6;MA:28.6,-9.5;MC:43.7,7.4;MD:47.0,28.5;ME:42.7,19.4;MG:-18.0,47.0;MK:41.7,21.7;ML:14.2,-5.7;MM:20.0,97.1;MN:47.2,104.7;MO:22.2,113.5;MR:19.0,-12.3;MT:35.9,14.4;MU:-20.3,57.6;MV:3.2,73.2;MW:-12.9,34.1;MX:23.8,-102.9;MY:3.7,114.6;MZ:-18.1,34.7;NA:-21.5,18.0;NC:-21.2,165.5;NE:15.4,8.6;NG:9.7,8.4;NI:13.1,-85.0;NL:52.2,5.3;NO:61.0,9.0;NP:28.3,84.4;NZ:-43.5,171.0;OM:20.8,56.4;PA:8.5,-80.4;PE:-7.9,-74.0;PG:-7.8,146.1;PH:15.4,121.8;PK:30.7,69.3;PL:51.8,19.5;PR:18.3,-66.4;PS:31.9,35.3;PT:39.7,-8.0;PY:-23.3,-57.6;QA:25.2,51.2;RO:45.9,25.2;RS:43.8,20.9;RU:61.5,96.0;RW:-2.0,29.9;SA:24.1,44.1;SB:-7.9,159.1;SD:13.1,29.5;SE:63.0,16.8;SG:1.35,103.8;SI:46.1,15.0;SK:48.8,19.3;SL:8.5,-11.6;SM:43.9,12.4;SN:13.8,-14.6;SO:6.5,46.8;SR:3.8,-55.9;SS:7.9,30.2;SV:13.8,-88.9;SY:35.1,37.9;SZ:-26.4,31.5;TD:13.0,17.9;TF:-49.1,69.5;TG:8.7,0.9;TH:13.0,100.7;TJ:38.5,71.0;TL:-8.8,125.8;TM:39.2,58.5;TN:34.1,9.8;TR:38.5,37.2;TT:10.5,-61.5;TW:23.9,121.1;TZ:-6.5,34.2;UA:48.6,30.2;UG:1.3,31.9;US:39.5,-98.4;UY:-32.8,-56.1;UZ:41.0,65.6;VE:7.2,-66.8;VN:16.9,105.9;VU:-15.4,166.9;YE:15.6,46.5;ZA:-28.3,25.0;ZM:-13.0,27.9;ZW:-18.8,29.6";
        private static Dictionary<string, (double Lat, double Lon)>? _centroids;
        private static Dictionary<string, (double Lat, double Lon)> Centroids => _centroids ??= CentroidData.Split(';')
            .Select(e => e.Split(':')).Where(p => p.Length == 2)
            .ToDictionary(p => p[0], p => { var ll = p[1].Split(','); return (double.Parse(ll[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(ll[1], System.Globalization.CultureInfo.InvariantCulture)); });

        private static readonly Regex HostToken = new(@"(?:^|[.\-])([a-z]{3})\d", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>A city from an airport code in a router name ("fra16s52-in-f14.1e100.net" → Frankfurt).</summary>
        public static (string City, double Lat, double Lon)? AirportFromHost(string? host)
        {
            if (string.IsNullOrWhiteSpace(host)) return null;
            foreach (Match m in HostToken.Matches(host))
                if (Airports.TryGetValue(m.Groups[1].Value, out var a)) return a;
            return null;
        }

        /// <summary>The best place known for an address, or null (private addresses have no place).</summary>
        public static Place? Locate(string ip, string? host)
        {
            if (!IPAddress.TryParse(ip, out var addr) || IsPrivate(addr) || IsCarrierNat(addr)) return null;
            if (AirportFromHost(host) is { } a) return new Place(a.Lat, a.Lon, a.City, true);
            if (Online(ip) is { Lat: not 0.0 } o) return new Place(o.Lat, o.Lon, string.IsNullOrEmpty(o.City) ? o.Country : o.City, true);
            string? cc = GeoIpService.CountryCode(addr);
            if (cc != null && Centroids.TryGetValue(cc.ToUpperInvariant(), out var c)) return new Place(c.Lat, c.Lon, cc.ToUpperInvariant(), false);
            return null;
        }

        /// <summary>The country code of an address from the bundled table (no network).</summary>
        public static string? Country(string ip) => IPAddress.TryParse(ip, out var a) && !IsPrivate(a) ? GeoIpService.CountryCode(a)?.ToUpperInvariant() : null;

        // ── online (ipinfo.io), only when allowed ─────────────────────────────────────────────────────────────────
        public sealed record OnlineInfo(string Org, string City, string Country, double Lat, double Lon);
        private static readonly ConcurrentDictionary<string, OnlineInfo?> _online = new();
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6) };

        public static OnlineInfo? Online(string ip) => _online.TryGetValue(ip, out var o) ? o : null;

        /// <summary>The owner without the network number: "AS15169 Google LLC" → "Google LLC".</summary>
        public static string OwnerName(string org) => Regex.Replace(org ?? "", @"^AS\d+\s+", "");

        /// <summary>Looks up the public addresses not looked up yet (at most 4 at a time). Errors are logged and skipped.</summary>
        public static async Task LookupOnlineAsync(IEnumerable<string> ips, CancellationToken ct)
        {
            var todo = ips.Where(i => IPAddress.TryParse(i, out var a) && !IsPrivate(a) && !IsCarrierNat(a) && !_online.ContainsKey(i)).Distinct().ToList();
            using var gate = new SemaphoreSlim(4);
            await Task.WhenAll(todo.Select(async ip =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    using var doc = JsonDocument.Parse(await _http.GetStringAsync($"https://ipinfo.io/{ip}/json", ct).ConfigureAwait(false));
                    var r = doc.RootElement;
                    string S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                    double lat = 0, lon = 0;
                    var loc = S("loc").Split(',');
                    if (loc.Length == 2)
                    {
                        double.TryParse(loc[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lat);
                        double.TryParse(loc[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lon);
                    }
                    _online[ip] = new OnlineInfo(OwnerName(S("org")), S("city"), S("country"), lat, lon);
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { AppLogger.Debug($"ipinfo {ip}: {ex.Message}"); _online[ip] = null; }
                finally { gate.Release(); }
            })).ConfigureAwait(false);
        }
    }
}
