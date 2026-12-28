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
        private const int OrchestraLimit = 12;
        private const int VoicePacketLimit = 3;
        private static readonly char[] Separators = { ',', ' ', '\t', '\n', '\r' };
        private static readonly HashSet<string> VoicePrograms = new HashSet<string>(StringComparer.Ordinal)
        {
            "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "browser.exe", "opera.exe",
            "discord.exe", "discordptb.exe", "discordcanary.exe", "vesktop.exe"
        };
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

        public static string NormalizeVoiceApps(string input)
        {
            if (string.IsNullOrEmpty(input)) return "chrome.exe";
            string apps = NormalizeApps(input);
            if (apps.Split(',').Any(app => !VoicePrograms.Contains(app)))
                throw new ArgumentException("Для голосовой связи выбери браузер или приложение Discord из списка.");
            return apps;
        }

        public static string NormalizeOrchestra(string input)
        {
            return string.Join(",", ReadOrchestra(input).Select(i => i.ToString(CultureInfo.InvariantCulture)));
        }

        // The indices are data, never Lua arguments. Keep user ordering, reject
        // gaps and repeats, and assign native 1-based positions only at emission.
        private static int[] ReadOrchestra(string input)
        {
            if (string.IsNullOrEmpty(input)) return new int[0];
            const string error = "Выбери от 2 до 12 разных стратегий HTTPS для оркестратора.";
            if (input.Length > ListLimit) throw new ArgumentException(error);
            string[] fields = input.Split(',');
            if (fields.Length < 2 || fields.Length > OrchestraLimit) throw new ArgumentException(error);
            var indices = new int[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                string token = fields[i].Trim(' ', '\t');
                int index;
                if (token.Any(c => c < '0' || c > '9') ||
                    !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out index) ||
                    index < 0 || index >= Catalog.Names.Length || Array.IndexOf(indices, index, 0, i) >= 0)
                    throw new ArgumentException(error);
                indices[i] = index;
            }
            return indices;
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
            if (p.Voice < 0 || p.Voice >= Catalog.VoiceNames.Length)
                throw new ArgumentException("Проверь режим голосовой связи.");
            if (p.Threshold < 0 || p.Threshold > 5)
                throw new ArgumentException("Укажи от 1 до 5 ошибок или 0 для автоматического выбора.");

            string apps = NormalizeApps(p.Apps);
            if (p.OnlyApps && apps.Length == 0)
                throw new ArgumentException("Добавь хотя бы одно приложение или отключи ограничение по списку.");
            string voiceApps = NormalizeVoiceApps(p.VoiceApps);
            if (p.Voice != 0 && apps.Length != 0)
            {
                // Intersect with the global allow/deny list, even though its
                // bypass profiles also precede the voice profile in winws2.
                var custom = new HashSet<string>(apps.Split(','), StringComparer.Ordinal);
                voiceApps = Join(voiceApps.Split(',').Where(app => custom.Contains(app) == p.OnlyApps));
                if (voiceApps.Length == 0)
                    throw new ArgumentException("Все приложения для голосовой связи исключены в настройках профиля.");
            }
            int[] orchestra = ReadOrchestra(p.Orchestra);
            List<DomainRule> rules = ReadRules(p.Rules);
            string[] extra = ReadList("Свои сайты", p.Extra);
            var skip = new List<string>(ReadList("Исключения", p.Exclude));
            for (int i = 0; i < p.Map.Length; i++)
                if (p.Map[i] == '-') skip.AddRange(Catalog.Items[i].Hosts.Split(','));

            // Preserve the order of custom rules even if a strategy repeats.
            // More specific rules can intentionally precede a parent domain.
            var direct = new List<DomainRule>();
            var covered = new HashSet<string>(skip, StringComparer.Ordinal);
            var active = new List<string>();
            foreach (DomainRule rule in rules)
            {
                string[] hosts = rule.Hosts.Where(h => !IsExcluded(h, covered)).ToArray();
                if (hosts.Length == 0) continue;
                direct.Add(new DomainRule(rule.Strategy, hosts));
                active.AddRange(hosts);
                covered.UnionWith(hosts);
            }

            // A pinned service remains fixed even when its strategy happens
            // to have the same index as the global one. Only 'x' inherits.
            var groups = Catalog.Names.Select(t => new List<string>()).ToArray();
            var inherited = new List<string>();
            for (int i = 0; i < p.Map.Length; i++)
            {
                char selection = p.Map[i];
                if (selection == '-') continue;
                var group = selection == 'x' ? inherited : groups[Catalog.Decode(selection)];
                foreach (string host in Catalog.Items[i].Hosts.Split(','))
                {
                    if (IsExcluded(host, covered)) continue;
                    group.Add(host);
                    active.Add(host);
                }
            }
            foreach (string host in extra)
            {
                if (IsExcluded(host, covered)) continue;
                inherited.Add(host);
                active.Add(host);
            }
            bool web = p.All || active.Count != 0;
            if (!web && p.Voice == 0)
                throw new ArgumentException("Включи хотя бы один сервис или добавь домен вне исключений.");

            bool useDefault = p.All || inherited.Count != 0;
            bool adaptive = useDefault && orchestra.Length != 0;
            string http = Catalog.HttpSetting(p.Http);
            var args = new List<string>();
            if (web) args.Add("--wf-tcp-out=" + (http == null ? "443" : "80,443"));
            if (adaptive) args.Add("--wf-tcp-in=443");
            args.Add("--wf-filter-lan=1");
            if (web && p.Quic) args.Add("--wf-udp-out=443");
            if (p.Voice != 0) AddVoiceFilters(args);
            args.Add("--lua-init=@zapret-lib.lua");
            args.Add("--lua-init=@zapret-antidpi.lua");
            if (adaptive) args.Add("--lua-init=@zapret-auto.lua");
            if (adaptive || p.Voice != 0) args.Add("--lua-init=@z3-events.lua");
            args.Add("--applist=vpn:" + VpnProcesses);
            if (apps.Length != 0) args.Add("--applist=custom:" + apps);
            if (p.Voice != 0) args.Add("--applist=voice:" + voiceApps);

            // winws2 picks the first matching profile. Empty profiles bypass
            // traffic. Never let a user include VPNs or unidentified processes.
            args.Add("--filter-applist=vpn");
            args.Add("--new --filter-app-status=unknown");
            if (apps.Length != 0)
                args.Add("--new --filter-applist=custom" + (p.OnlyApps ? " --filter-applist-neg=1" : ""));
            if (web && skip.Count != 0) args.Add("--new --hostlist-domains=" + Join(skip));

            foreach (DomainRule rule in direct)
                AddTcp(args, rule.Strategy, Join(rule.Hosts), http, p.Limit);
            for (int i = 0; i < groups.Length; i++)
                if (groups[i].Count != 0)
                    AddTcp(args, i, Join(groups[i]), http, p.Limit);
            if (useDefault)
            {
                string hosts = p.All ? null : Join(inherited);
                if (adaptive) AddOrchestra(args, orchestra, p.Threshold, hosts, http, p.Limit);
                else AddTcp(args, p.Strategy, hosts, http, p.Limit);
            }

            if (p.Voice != 0) AddVoice(args, p.Voice, p.Limit);
            if (web && p.Quic)
            {
                args.Add("--new --filter-udp=443 --filter-l7=quic");
                if (!p.All) args.Add("--hostlist-domains=" + Join(active));
                AddLimit(args, p.Limit);
                args.Add("--payload=quic_initial --lua-desync=" + Catalog.UdpSetting(p.Udp));
            }
            string command = string.Join(" ", args);
            if (command.Length > 30000)
                throw new ArgumentException("Сократи списки сайтов или стратегий. Профиль слишком большой для Windows.");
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

        private static void AddOrchestra(List<string> args, int[] indices, int threshold,
            string hosts, string http, int limit)
        {
            // A circular orchestrator owns all subsequent instances in its
            // profile. Keep plain HTTP separate so it neither rotates HTTPS
            // strategies nor gets skipped for lack of a strategy tag.
            if (http != null)
            {
                args.Add("--new --filter-tcp=80,443 --filter-l7=http");
                if (hosts != null) args.Add("--hostlist-domains=" + hosts);
                AddLimit(args, limit);
                args.Add("--payload=http_req --lua-desync=" + http);
            }

            args.Add("--new --filter-tcp=443 --filter-l7=tls");
            if (hosts != null) args.Add("--hostlist-domains=" + hosts);
            // zapret2 v1.0.9 manual, "Typical instance invocation scheme":
            // standard detectors use s32768/s4096 plus one TCP segment.
            // Only the observer sees both directions. The original, narrower
            // packet budget still applies to every outgoing ClientHello action.
            args.Add("--out-range=-s34228 --in-range=-s5556");
            args.Add("--lua-desync=z3_circular:reqhost:fails=" +
                (threshold == 0 ? 2 : threshold).ToString(CultureInfo.InvariantCulture));
            args.Add("--in-range=x");
            AddLimit(args, limit);
            args.Add("--payload=tls_client_hello");
            for (int i = 0; i < indices.Length; i++)
                args.Add("--lua-desync=" + Catalog.TlsSetting(indices[i]) + ":strategy=" +
                    (i + 1).ToString(CultureInfo.InvariantCulture));
        }

        // Adapted from bol-van/zapret2 v1.0.9 (MIT), init.d/windivert.filter.examples/
        // windivert_part.{stun,discord_media}.txt. These are fixed expressions,
        // never assembled from preset text. Narrow STUN to binding requests and
        // successful responses. Discord discovery is IPv4 and outbound only.
        private const string MediaPorts =
            "({0}>=50000 and {0}<=50099 or {0}>=19294 and {0}<=19344)";
        private const string StunPorts = "({0}>=3478 and {0}<=3479 or " + MediaPorts + ")";
        private const string StunHeader = " and udp.PayloadLength>=20 and udp.Payload32[1]=0x2112A442";
        private static readonly string DiscoveryPadding = string.Join(" and ", Enumerable.Range(2, 16)
            .Select(i => "udp.Payload32[" + i.ToString(CultureInfo.InvariantCulture) + "]=0"));

        private static void AddVoiceFilters(List<string> args)
        {
            args.Add("--wf-raw-part=\"outbound and udp and " + string.Format(StunPorts, "udp.DstPort") +
                StunHeader + " and udp.Payload16[0]=0x0001\"");
            args.Add("--wf-raw-part=\"inbound and udp and " + string.Format(StunPorts, "udp.SrcPort") +
                StunHeader + " and udp.Payload16[0]=0x0101\"");
            args.Add("--wf-raw-part=\"outbound and ip and udp and " + string.Format(MediaPorts, "udp.DstPort") +
                " and udp.PayloadLength=74 and udp.Payload32[0]=0x00010046 and " + DiscoveryPadding + "\"");
        }

        private static void AddVoice(List<string> args, int mode, int limit)
        {
            // A flow can carry DTLS and media after STUN. Match the payload
            // again on each packet, even when the flow already matched L7.
            args.Add("--new --filter-applist=voice --filter-udp=3478-3479,19294-19344,50000-50099");
            args.Add("--filter-l7=stun,discord --payload=stun,discord_ip_discovery");
            AddLimit(args, limit == 0 ? VoicePacketLimit : Math.Min(limit, VoicePacketLimit));
            args.Add("--in-range=-d" + VoicePacketLimit.ToString(CultureInfo.InvariantCulture));
            args.Add("--lua-desync=z3_voice --in-range=x");
            args.Add("--lua-desync=" + Catalog.VoiceSetting(mode));
        }
    }

    // Only the two session processes need this small, bounded message. Never transfer
    // a command line, an executable path, a script or the user's profile name over IPC.
    internal static class SessionPacket
    {
        // Four normalized 4096-byte ASCII lists. The additional 512 bytes
        // cover the header, UTF-8 service map, 10 known names and 12 indices.
        internal const int Capacity = 4 * Profiles.ListLimit + 512;
        private const string Version = "Z3.2";
        private const int FieldCount = 17;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static string Prefix(Guid id) { return @"Local\Zapret3." + id.ToString("N"); }

        // Only Rules is multiline. Keep it last when extending the schema.
        private static string Body(Preset p)
        {
            if (Profiles.Validate(p) != null) throw new InvalidDataException();
            return string.Join("\n", Version, p.All ? "1" : "0", p.Quic ? "1" : "0",
                p.Strategy.ToString(CultureInfo.InvariantCulture), p.Map,
                Profiles.Normalize(p.Extra), Profiles.Normalize(p.Exclude),
                p.OnlyApps ? "1" : "0", Profiles.NormalizeApps(p.Apps),
                p.Http.ToString(CultureInfo.InvariantCulture), p.Udp.ToString(CultureInfo.InvariantCulture),
                p.Limit.ToString(CultureInfo.InvariantCulture), p.Voice.ToString(CultureInfo.InvariantCulture),
                Profiles.NormalizeVoiceApps(p.VoiceApps), Profiles.NormalizeOrchestra(p.Orchestra),
                p.Threshold.ToString(CultureInfo.InvariantCulture), Profiles.NormalizeRules(p.Rules));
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
            string[] fields = body.Split(new[] { '\n' }, FieldCount);
            if (fields.Length != FieldCount || fields[0] != Version) throw new InvalidDataException();
            var p = new Preset("Сеанс", fields[1] == "1", fields[2] == "1", Number(fields[3]))
            {
                Map = fields[4], Extra = fields[5], Exclude = fields[6],
                OnlyApps = fields[7] == "1", Apps = fields[8], Http = Number(fields[9]),
                Udp = Number(fields[10]), Limit = Number(fields[11]), Voice = Number(fields[12]),
                VoiceApps = fields[13], Orchestra = fields[14], Threshold = Number(fields[15]), Rules = fields[16]
            };
            // Validate just the private snapshot. Require its exact canonical
            // encoding, including flags, decimal indices and list separators.
            if (Body(p) != body) throw new InvalidDataException();
            return p;
        }
    }
}
