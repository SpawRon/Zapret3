using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;

namespace Z3
{
    internal static class Profiles
    {
        internal const int ListLimit = 4096;
        private const int DomainLimit = 256;
        private const int RuleLimit = 12;
        private static readonly char[] Separators = { ',', ' ', '\t', '\n', '\r' };
        private const string VpnProcesses =
            "link-core.exe,privatelink.exe,karing.exe,karingservice.exe,karingcore.exe," +
            "sing-box.exe,xray.exe,v2ray.exe,mihomo.exe,clash.exe,wireguard.exe," +
            "openvpn.exe,tor.exe,warp-svc.exe";

        private sealed class DomainRule
        {
            internal readonly int Strategy;
            internal readonly string[] Hosts;

            internal DomainRule(int strategy, string[] hosts)
            {
                Strategy = strategy;
                Hosts = hosts;
            }

            internal string Canonical()
            {
                return Strategy.ToString(CultureInfo.InvariantCulture) + " " + string.Join(",", Hosts);
            }
        }

        public static string Validate(Preset p)
        {
            try { Build(p); return null; }
            catch (ArgumentException e) { return e.Message; }
        }

        public static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            if (input.Length > ListLimit)
                throw new ArgumentException("Сократи список до 4096 символов.");

            var idn = new IdnMapping { UseStd3AsciiRules = true };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var names = new List<string>();
            var words = input.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
            {
                string domain;
                try
                {
                    domain = idn.GetAscii(words[i]).ToLowerInvariant();
                    if (!IsDomain(domain) || idn.GetAscii(idn.GetUnicode(domain)) != domain)
                        throw new ArgumentException();
                }
                catch (ArgumentException)
                {
                    throw new ArgumentException("Проверь домен №" + (i + 1) +
                        ". Укажи только имя сайта, например example.org, без https://, порта или пути.");
                }
                if (seen.Add(domain)) names.Add(domain);
                if (names.Count > DomainLimit)
                    throw new ArgumentException("В одном списке может быть до 256 доменов.");
            }

            string result = string.Join(",", names);
            if (result.Length > ListLimit)
                throw new ArgumentException("После преобразования доменов список длиннее 4096 символов.");
            return result;
        }

        // Recheck the converted alphabet explicitly. No winws2 hostlist prefixes, wildcards,
        // new options, paths, quotes or comments can cross this boundary.
        private static bool IsDomain(string domain)
        {
            if (domain.Length > 253) return false;
            var labels = domain.Split('.');
            if (labels.Length < 2) return false;
            foreach (string label in labels)
            {
                if (label.Length < 1 || label.Length > 63 ||
                    label[0] == '-' || label[label.Length - 1] == '-') return false;
                foreach (char c in label)
                    if (!Letter(c) && !(c >= '0' && c <= '9') && c != '-') return false;
            }
            string tld = labels[labels.Length - 1];
            return tld.Length >= 2 && (tld.All(Letter) || tld.StartsWith("xn--", StringComparison.Ordinal));
        }

        private static bool Letter(char c) { return c >= 'a' && c <= 'z'; }

        public static string NormalizeApps(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            if (input.Length > ListLimit)
                throw new ArgumentException("Сократи список приложений до 4096 символов.");

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var names = new List<string>();
            string[] words = input.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
            {
                string word = words[i];
                // Check the original alphabet before case folding. In particular,
                // never allow the @file syntax, paths or additional arguments.
                if (word.Length < 5 || word.Length > 255 || word[0] == '.' || word[0] == '-' ||
                    word.Contains("..") || !word.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    word.Any(c => !Letter(c) && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') &&
                        c != '-' && c != '_' && c != '.'))
                    throw new ArgumentException("Проверь приложение №" + (i + 1) +
                        ". Укажи только имя файла, например firefox.exe, без пути и пробелов.");
                string name = word.ToLowerInvariant();
                if (seen.Add(name)) names.Add(name);
            }
            return string.Join(",", names);
        }

        public static string NormalizeRules(string input)
        {
            return string.Join("\n", ReadRules(input).Select(r => r.Canonical()));
        }

        private static List<DomainRule> ReadRules(string input)
        {
            var rules = new List<DomainRule>();
            if (string.IsNullOrEmpty(input)) return rules;
            if (input.Length > ListLimit)
                throw new ArgumentException("Сократи правила до 4096 символов.");

            int length = 0;
            string[] lines = input.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim(' ', '\t');
                if (line.Length == 0) continue;
                if (rules.Count == RuleLimit)
                    throw new ArgumentException("В одном пресете может быть до 12 правил.");
                string field = "Правила, строка " + (i + 1);
                int split = line.IndexOfAny(new[] { ' ', '\t' });
                int strategy;
                if (split < 1 || line.IndexOf('\0') >= 0 ||
                    !int.TryParse(line.Substring(0, split), NumberStyles.None, CultureInfo.InvariantCulture, out strategy) ||
                    strategy < 0 || strategy >= Catalog.Names.Length)
                    throw new ArgumentException(field + ". Укажи номер стратегии и домены, например 0 example.org.");
                string[] hosts = ReadList(field, line.Substring(split + 1));
                if (hosts.Length == 0)
                    throw new ArgumentException(field + ". Добавь хотя бы один домен.");

                var rule = new DomainRule(strategy, hosts);
                length += rule.Canonical().Length + (rules.Count == 0 ? 0 : 1);
                if (length > ListLimit)
                    throw new ArgumentException("После преобразования доменов правила длиннее 4096 символов.");
                rules.Add(rule);
            }
            return rules;
        }

        private static string[] ReadList(string field, string input)
        {
            try { return Normalize(input).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); }
            catch (ArgumentException e) { throw new ArgumentException(field + ". " + e.Message); }
        }

        private static bool IsExcluded(string domain, HashSet<string> excluded)
        {
            // winws2 also matches subdomains of each listed domain.
            for (;;)
            {
                if (excluded.Contains(domain)) return true;
                int dot = domain.IndexOf('.');
                if (dot < 0) return false;
                domain = domain.Substring(dot + 1);
            }
        }

        public static string Build(Preset p)
        {
            if (p == null) throw new ArgumentException("Выбери профиль.");
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 48 || p.Name.Any(char.IsControl))
                throw new ArgumentException("Укажи название профиля до 48 символов в одну строку.");
            if (p.Strategy < 0 || p.Strategy >= Catalog.Names.Length)
                throw new ArgumentException("Выбери стратегию из списка.");
            if (p.Map == null || p.Map.Length != Catalog.Items.Length ||
                p.Map.Any(c => c != 'x' && c != '-' && Catalog.Decode(c) < 0))
                throw new ArgumentException("Проверь стратегии в списке сервисов.");
            if (p.Http < 0 || p.Http >= Catalog.HttpNames.Length ||
                p.Udp < 0 || p.Udp >= Catalog.UdpNames.Length)
                throw new ArgumentException("Проверь настройки HTTP и QUIC.");
            if (p.Limit < 0 || p.Limit > 32)
                throw new ArgumentException("Укажи от 1 до 32 пакетов или 0 без ограничения.");

            string apps = NormalizeApps(p.Apps);
            if (p.OnlyApps && apps.Length == 0)
                throw new ArgumentException("Добавь хотя бы одно приложение или отключи ограничение по списку.");
            List<DomainRule> rules = ReadRules(p.Rules);
            string[] extra = ReadList("Свои сайты", p.Extra);
            var skip = new List<string>(ReadList("Исключения", p.Exclude));
            for (int i = 0; i < p.Map.Length; i++)
                if (p.Map[i] == '-') skip.AddRange(Catalog.Items[i].Hosts.Split(','));

            string http = Catalog.HttpSetting(p.Http);
            string ports = http == null ? "443" : "80,443";
            var args = new List<string> { "--wf-tcp-out=" + ports, "--wf-filter-lan=1" };
            if (p.Quic) args.Add("--wf-udp-out=443");
            args.Add("--lua-init=@zapret-lib.lua");
            args.Add("--lua-init=@zapret-antidpi.lua");
            args.Add("--applist=vpn:" + VpnProcesses);
            if (apps.Length != 0) args.Add("--applist=custom:" + apps);

            // winws2 picks the first matching profile. Empty profiles bypass
            // traffic. Never let a user include VPNs or unidentified processes.
            args.Add("--filter-applist=vpn");
            args.Add("--new --filter-app-status=unknown");
            if (apps.Length != 0)
                args.Add("--new --filter-applist=custom" + (p.OnlyApps ? " --filter-applist-neg=1" : ""));
            if (skip.Count != 0) args.Add("--new --hostlist-domains=" + Join(skip));

            // Preserve the order of custom rules even if a strategy repeats.
            // More specific rules can intentionally precede a parent domain.
            var covered = new HashSet<string>(skip, StringComparer.Ordinal);
            var active = new List<string>();
            foreach (DomainRule rule in rules)
            {
                string[] hosts = rule.Hosts.Where(h => !IsExcluded(h, covered)).ToArray();
                if (hosts.Length == 0) continue;
                AddTcp(args, rule.Strategy, Join(hosts), http, p.Limit);
                active.AddRange(hosts);
                covered.UnionWith(hosts);
            }

            // Give explicit service choices precedence over Extra and the blanket web rule.
            var groups = Catalog.Names.Select(t => new List<string>()).ToArray();
            for (int i = 0; i < p.Map.Length; i++)
            {
                char selection = p.Map[i];
                if (selection == '-') continue;
                int strategy = selection == 'x' ? p.Strategy : Catalog.Decode(selection);
                foreach (string host in Catalog.Items[i].Hosts.Split(','))
                {
                    if (IsExcluded(host, covered)) continue;
                    groups[strategy].Add(host);
                    active.Add(host);
                }
            }
            foreach (string host in extra)
            {
                if (IsExcluded(host, covered)) continue;
                groups[p.Strategy].Add(host);
                active.Add(host);
            }
            if (!p.All && active.Count == 0)
                throw new ArgumentException("Включи хотя бы один сервис или добавь домен вне исключений.");

            for (int i = 0; i < groups.Length; i++)
                if (i != p.Strategy && groups[i].Count != 0)
                    AddTcp(args, i, Join(groups[i]), http, p.Limit);
            if (p.All || groups[p.Strategy].Count != 0)
                AddTcp(args, p.Strategy, p.All ? null : Join(groups[p.Strategy]), http, p.Limit);

            if (p.Quic)
            {
                args.Add("--new --filter-udp=443 --filter-l7=quic");
                if (!p.All) args.Add("--hostlist-domains=" + Join(active));
                AddLimit(args, p.Limit);
                args.Add("--payload=quic_initial --lua-desync=" + Catalog.UdpSetting(p.Udp));
            }
            string command = string.Join(" ", args);
            if (command.Length > 30000)
                throw new ArgumentException("Сократи списки сайтов. Профиль слишком большой для Windows.");
            return command;
        }

        private static string Join(IEnumerable<string> hosts)
        {
            return string.Join(",", hosts.Distinct(StringComparer.Ordinal));
        }

        private static void AddLimit(List<string> args, int limit)
        {
            // Inclusive upper bound. Count data packets, since winws2 skips
            // empty ACKs by default. This filter applies within one profile.
            if (limit > 0) args.Add("--out-range=-d" + limit.ToString(CultureInfo.InvariantCulture));
        }

        private static void AddTcp(List<string> args, int strategy, string hosts, string http, int limit)
        {
            args.Add(http == null ? "--new --filter-tcp=443 --filter-l7=tls" :
                "--new --filter-tcp=80,443 --filter-l7=http,tls");
            if (hosts != null) args.Add("--hostlist-domains=" + hosts);
            AddLimit(args, limit);
            args.Add("--payload=tls_client_hello --lua-desync=" + Catalog.TlsSetting(strategy));
            if (http != null) args.Add("--payload=http_req --lua-desync=" + http);
        }
    }

    // Only the two session processes need this small, bounded message. Never transfer
    // a command line, an executable path, a script or the user's profile name over IPC.
    internal static class SessionPacket
    {
        // Four normalized ASCII lists, plus the header and UTF-8 service map.
        internal const int Capacity = 4 * Profiles.ListLimit + 512;
        private const string Version = "Z3.2";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static string Prefix(Guid id) { return @"Local\Zapret3." + id.ToString("N"); }

        // Only Rules is multiline. Keep it last and split at most 12 times.
        private static string Body(Preset p)
        {
            if (Profiles.Validate(p) != null) throw new InvalidDataException();
            return string.Join("\n", Version, p.All ? "1" : "0", p.Quic ? "1" : "0",
                p.Strategy.ToString(CultureInfo.InvariantCulture), p.Map,
                Profiles.Normalize(p.Extra), Profiles.Normalize(p.Exclude),
                p.OnlyApps ? "1" : "0", Profiles.NormalizeApps(p.Apps),
                p.Http.ToString(CultureInfo.InvariantCulture), p.Udp.ToString(CultureInfo.InvariantCulture),
                p.Limit.ToString(CultureInfo.InvariantCulture), Profiles.NormalizeRules(p.Rules));
        }

        internal static void Write(MemoryMappedFile map, Preset p)
        {
            byte[] data = Utf8.GetBytes(Body(p));
            if (data.Length > Capacity - sizeof(int)) throw new InvalidDataException();
            using (var view = map.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.Write))
            {
                view.Write(0, data.Length);
                view.WriteArray(sizeof(int), data, 0, data.Length);
            }
        }

        private static int Number(string field)
        {
            int value;
            if (!int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException();
            return value;
        }

        internal static Preset Read(MemoryMappedFile map)
        {
            byte[] data;
            using (var view = map.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.Read))
            {
                int count = view.ReadInt32(0);
                if (count < 1 || count > Capacity - sizeof(int)) throw new InvalidDataException();
                data = new byte[count];
                if (view.ReadArray(sizeof(int), data, 0, count) != count) throw new InvalidDataException();
            }
            string body;
            try { body = Utf8.GetString(data); }
            catch (DecoderFallbackException e) { throw new InvalidDataException("Повреждён профиль сеанса.", e); }
            string[] fields = body.Split(new[] { '\n' }, 13);
            if (fields.Length != 13 || fields[0] != Version) throw new InvalidDataException();
            var p = new Preset("Сеанс", fields[1] == "1", fields[2] == "1", Number(fields[3]))
            {
                Map = fields[4], Extra = fields[5], Exclude = fields[6],
                OnlyApps = fields[7] == "1", Apps = fields[8], Http = Number(fields[9]),
                Udp = Number(fields[10]), Limit = Number(fields[11]), Rules = fields[12]
            };
            // Validate just the private snapshot. Require its exact canonical
            // encoding, including flags, decimal indices and list separators.
            if (Body(p) != body) throw new InvalidDataException();
            return p;
        }
    }
}
