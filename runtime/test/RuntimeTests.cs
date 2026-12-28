using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Z3
{
    // Test-only stand-ins. This executable has no UAC manifest or real payload.
    internal static class Stamp { internal const string Hash = "offline"; }
    internal static class Payload
    {
        internal static readonly Dictionary<string, string> Files = new Dictionary<string, string>();
    }

    internal static class RuntimeTests
    {
        private static int passed;

        private static void Check(bool success, string label)
        {
            if (!success) throw new Exception("FAIL " + label);
            passed++;
        }

        private static void Reject<T>(Action action, string label) where T : Exception
        {
            try { action(); }
            catch (T) { passed++; return; }
            throw new Exception("Expected " + typeof(T).Name + " for " + label);
        }

        private static void Domains()
        {
            Check(Profiles.Normalize(" A.ORG,\tb.net \r\n A.org ,,") == "a.org,b.net", "separators and duplicates");
            Check(Profiles.Normalize("пример.рф, XN--E1AFMKFD.XN--P1AI") == "xn--e1afmkfd.xn--p1ai", "IDN");
            Check(Profiles.Normalize(null) == "", "optional list");
            foreach (string input in new[]
            {
                "example.org --lua-init=@evil.lua", "a.org\n--new", "a.org --filter-tcp=9000",
                "--hostlist-domains=b.com", "a.org\0b.net", "a.com:443", "https://x.org", "foo/bar.com",
                "test..org", ".test.org", "test.org.", "_internal.org", "a.e-3", "-x.org", "x-.org",
                "127.0.0.1", "localhost", "*.org", "a.org;evil.net", "!t.me", "^t.me", "#t.me", "\"t.me\"",
                new string('a', 64) + ".com", new string(',', 4097),
                string.Join(",", Enumerable.Range(1, 257).Select(i => "d" + i + ".org"))
            })
                Reject<ArgumentException>(() => Profiles.Normalize(input), input);

            string label = new string('a', 63);
            string domain = label + "." + label + "." + label + "." + new string('b', 61);
            Check(Profiles.Normalize(domain) == domain, "253-byte domain");
            Reject<ArgumentException>(() => Profiles.Normalize(domain + "b"), "254-byte domain");
        }

        private static Preset Selection()
        {
            var p = new Preset("Example", false, false, 0);
            p.Map = new string('-', Catalog.Items.Length);
            return p;
        }

        private static void Rules()
        {
            var p = Selection();
            Check(Profiles.Validate(p) != null, "empty selection");
            p.Extra = "docs.example.org";
            Check(Profiles.Validate(p) == null, "custom only");
            p.Exclude = "example.org";
            Check(Profiles.Validate(p) != null, "parent domain takes precedence");
            p.Exclude = "";
            p.Extra = "youtube.com, m.youtube.com";
            Check(Profiles.Validate(p) != null, "bypassed service wins over extra");

            p = new Preset("Name cannot become --new", true, false, 0);
            string all = Profiles.Build(p);
            Check(all.Contains("--wf-tcp-out=80,443") && all.Contains("--wf-filter-lan=1"), "web ports");
            Check(!all.Contains("udp") && !all.Contains("quic") && !all.Contains("--hostlist"), "TCP-only all");
            Check(all.Contains("--filter-applist=vpn --new --filter-app-status=unknown --new --filter-tcp"), "VPN priority");
            Check(!all.Contains("cannot"), "ignore name in command");

            p.Strategy = 0;
            p.Set(0, '5');
            p.Set(1, '-');
            p.Exclude = "ytimg.com";
            p.Quic = true;
            string[] rules = Profiles.Build(p).Split(new[] { " --new " }, StringSplitOptions.None);
            Check(rules.Length == 6, "profile count");
            Check(rules[2].StartsWith("--hostlist-domains=ytimg.com,youtube.com") &&
                !rules[2].Contains("--lua-desync"), "first match excludes");
            Check(rules[3].Contains("--hostlist-domains=googlevideo.com") &&
                rules[3].Contains("--payload=tls_client_hello --lua-desync=multisplit:pos=host+1"), "override");
            Check(!rules[4].Contains("--hostlist-domains") && rules[4].Contains("multidisorder:pos=1,midsld"), "default");
            Check(rules[0].Contains("--wf-udp-out=443") && rules[5].StartsWith("--filter-udp=443 --filter-l7=quic") &&
                !rules[5].Contains("--hostlist-domains"), "QUIC all");

            p.All = false;
            p.Extra = "docs.example.org youtube.com";
            rules = Profiles.Build(p).Split(new[] { " --new " }, StringSplitOptions.None);
            Check(!rules[4].Contains("youtube.com") && !rules[4].Contains("googlevideo.com") &&
                rules[4].Contains("docs.example.org"), "only selected default");
            Check(rules[5].Contains("docs.example.org") && rules[5].Contains("googlevideo.com") &&
                !rules[5].Contains("youtube.com") && !rules[5].Contains("ytimg.com"), "QUIC only selected");

            p = Selection();
            p.Set(0, '1');
            Check(Profiles.Build(p).Split(new[] { "--filter-tcp=" }, StringSplitOptions.None).Length == 2,
                "no wildcard fallback when only overrides are selected");
            foreach (var invalid in new Action<Preset>[]
            {
                a => a.Map = null, a => a.Map = "x", a => a.Set(0, '@'), a => a.Set(0, '8'),
                a => a.Name = " ", a => a.Name = "a\nb", a => a.Name = new string('z', 49),
                a => a.Strategy = -1, a => a.Strategy = Catalog.Names.Length, a => a.Extra = "bad",
                a => a.Exclude = "#example.org", a => a.Set(0, '\u0100'), a => a.Set(0, '\uffff'),
                a => a.Http = -1, a => a.Http = Catalog.HttpNames.Length,
                a => a.Udp = -1, a => a.Udp = Catalog.UdpNames.Length,
                a => a.Limit = -1, a => a.Limit = 33, a => a.OnlyApps = true,
                a => a.Apps = "@apps.exe", a => a.Rules = "3 --new",
                a => a.Voice = -1, a => a.Voice = Catalog.VoiceNames.Length,
                a => a.VoiceApps = "other.exe", a => a.Orchestra = "0,0",
                a => a.Threshold = -1, a => a.Threshold = 6
            })
            {
                var copy = p.Copy();
                invalid(copy);
                Check(!string.IsNullOrWhiteSpace(Profiles.Validate(copy)), "reject invalid data");
                Reject<ArgumentException>(() => Profiles.Build(copy), "build must validate independently");
            }
        }

        private static void Strategies()
        {
            string[] previous = {
                "multidisorder:pos=1,midsld", "multisplit:pos=midsld",
                "multisplit:pos=2,sniext+1,host+1,endhost-1", "multidisorder:pos=sniext+1,host+1",
                "multisplit:pos=2", "multisplit:pos=host+1", "multidisorder:pos=2", "multisplit:pos=sld,endsld",
                "multisplit:pos=1", "multisplit:pos=1,midsld", "multidisorder:pos=1",
                "multidisorder:pos=100,midsld,sniext+1,endhost-2,-10",
                "multidisorder_legacy:pos=1,midsld", "multidisorder_legacy:pos=6,midsld+2",
                "multisplit:pos=sld+1", "multisplit:pos=sld-1", "multisplit:pos=midsld-1", "multisplit:pos=midsld+1",
                "multisplit:pos=2,host,sld+1", "multisplit:pos=sniext+1,midsld", "multisplit:pos=sniext",
                "multisplit:pos=2,sniext+1", "multisplit:pos=4,midsld+2", "multisplit:pos=2,midsld-2",
                "multisplit:pos=2,32", "multisplit:pos=1,host+2,sld+2,sld+5,sniext+1,sniext+2,endhost-2",
                "multidisorder:pos=midsld-1", "multidisorder:pos=midsld", "multidisorder:pos=host+1",
                "multidisorder:pos=1,host+2,sld+2,sld+5,sniext+1,sniext+2,endhost-2",
                "multidisorder_legacy:pos=sniext+1,midsld", "multidisorder:pos=midsld,midsld+2"
            };
            Check(Catalog.Items.Length == 25 && Catalog.Names.Length >= 48, "service and strategy catalogs");
            Check(Catalog.Items[3].Hosts.Split(',').Contains("gateway.discord.gg") &&
                Catalog.Items[5].Hosts.Split(',').Contains("discord.media"), "Discord gateway and media indices");
            Check(Catalog.Names.Length == Catalog.Tips.Length && Catalog.Tips.All(t => !string.IsNullOrWhiteSpace(t)) &&
                Catalog.Names.Distinct().Count() == Catalog.Names.Length, "unique names and complete tips");
            Reject<ArgumentOutOfRangeException>(() => Catalog.Encode(-1), "negative map index");
            Reject<ArgumentOutOfRangeException>(() => Catalog.Encode(Catalog.Names.Length), "map upper bound");
            Check(Catalog.Decode('-') == -1 && Catalog.Decode('x') == -1, "reserved map symbols");

            var commands = new HashSet<string>();
            const string marker = @"(?:-?\d+|(?:host|endhost|sld|endsld|midsld|sniext)(?:[+-]\d+)?)";
            var allowed = new Regex(@"\A(?:multisplit|multidisorder|multidisorder_legacy):pos=" +
                marker + "(?:," + marker + @")*\z");
            for (int i = 0; i < Catalog.Names.Length; i++)
            {
                char code = Catalog.Encode(i);
                Check(Catalog.Decode(code) == i, "map round trip " + i);
                if (i < previous.Length)
                    Check(code == (i < 8 ? '0' + i : 0x100 + i) && Catalog.TlsSetting(i) == previous[i],
                        "stable 3.0 / 3.1 index " + i);
                Check(allowed.IsMatch(Catalog.TlsSetting(i)), "only documented TLS positions " + i);

                var p = new Preset("Test", true, false, i);
                string command = Profiles.Build(p);
                Check(commands.Add(command) && command.Contains("--lua-desync=" + Catalog.TlsSetting(i) + " "),
                    "unique global strategy " + i);
                p = Selection();
                p.Set(0, code);
                Check(Profiles.Build(p).Contains("--lua-desync=" + Catalog.TlsSetting(i) + " "), "service " + i);
            }
        }

        private static void AppLists()
        {
            Check(Profiles.NormalizeApps(null) == "", "optional applications");
            Check(Profiles.NormalizeApps(" FIREFOX.EXE,win_2.exe\r\n app-3.beta.exe\tFirefox.exe") ==
                "firefox.exe,win_2.exe,app-3.beta.exe", "application canonicalization");
            foreach (string input in new[]
            {
                "@list.exe", "--new.exe", "--new", "foo.exe=bar.exe", "foo.exe|bar.exe", "a.exe;evil.exe",
                "a.exe\0", "a.exe\".exe", "bad.*.exe", "pаth.exe", "тест.exe", "K.exe", "a..b.exe",
                ".exe", ".file.exe", "shell.cmd", "app.exe --lua-init=file", @"C:\apps\app.exe",
                "other/user.exe", "..\\app.exe", new string('a',252) + ".exe", new string(',',4097)
            })
                Reject<ArgumentException>(() => Profiles.NormalizeApps(input), "invalid executable name " + input);
            var p = new Preset("Test", true, true, 0) { OnlyApps = true, Apps = " ,\n " };
            Check(Profiles.Validate(p) != null, "empty allow list");
            p.Apps = "Firefox.exe,OPENVPN.EXE";
            string[] rules = SplitProfiles(p);
            Check(rules[0].Contains("--applist=custom:firefox.exe,openvpn.exe") &&
                rules[0].EndsWith("--filter-applist=vpn") && rules[1] == "--filter-app-status=unknown" &&
                rules[2] == "--filter-applist=custom --filter-applist-neg=1", "VPN and unknown bypass before allow list");
            p.OnlyApps = false;
            Check(SplitProfiles(p)[2] == "--filter-applist=custom", "deny list");
        }

        private static string[] SplitProfiles(Preset p)
        {
            return Profiles.Build(p).Split(new[] { " --new " }, StringSplitOptions.None);
        }

        private static void DomainRules()
        {
            Check(Profiles.NormalizeRules(null) == "" && Profiles.NormalizeRules(" \r\n\t") == "", "optional rules");
            Check(Profiles.NormalizeRules(" 12\tпример.рф, A.org, a.org\r\n\n0 b.org ") ==
                "12 xn--e1afmkfd.xn--p1ai,a.org\n0 b.org", "rule canonicalization");
            string twelve = string.Join("\n", Enumerable.Range(1,12).Select(i => i + " d" + i + ".org"));
            Check(Profiles.NormalizeRules(twelve) == twelve, "twelve rules");
            foreach (string input in new[]
            {
                "-1 a.org", "+1 a.org", "1.0 a.org", "1\0 a.org", "2,example.org", "2", "2 , ,",
                "0 @file", "1 --new", "2 foo.org --filter-tcp=9000", "2 bad/name.org", "2 *.org", "0 1.2.3.4",
                "1 example.org\n--new", "2 foo.org\rno-index.org", Catalog.Names.Length + " example.org",
                "4294967296 a.org", twelve + "\n1 extra.org", new string(' ',4097),
                "1 " + string.Join(",", Enumerable.Range(0,200).Select(i => "пример" + i + ".рф"))
            })
                Reject<ArgumentException>(() => Profiles.NormalizeRules(input), "invalid domain rule");

            var p = Selection();
            p.Quic = true;
            p.Rules = "0 youtube.com,sub.youtube.com\n5 sub.hidden.org";
            p.Exclude = "hidden.org";
            Check(Profiles.Validate(p) != null, "excluded-only rules do not enable a profile");
            p.Rules += "\n30 images.example.org\n10 example.org\n30 docs.test.org\n2 sub.example.org";
            string[] rules = SplitProfiles(p);
            Check(rules.Length == 7 && rules[2].StartsWith("--hostlist-domains=hidden.org") &&
                rules[3].Contains("=images.example.org ") && rules[3].Contains(Catalog.TlsSetting(30)) &&
                rules[4].Contains("=example.org ") && rules[4].Contains(Catalog.TlsSetting(10)) &&
                rules[5].Contains("=docs.test.org "), "custom order, repeated index and shadowed child");
            Check(rules[6].Contains("--hostlist-domains=images.example.org,example.org,docs.test.org "),
                "QUIC includes only enabled custom domains");

            p.Set(1, Catalog.Encode(28));
            p.Rules = "5 m.youtube.com";
            p.Extra = "other.org";
            rules = SplitProfiles(p);
            Check(rules[3].Contains("=m.youtube.com ") && rules[4].Contains("=youtube.com,") &&
                rules[4].Contains(Catalog.TlsSetting(28)) && rules[5].Contains("=other.org ") &&
                rules[6].Contains("m.youtube.com"), "custom before built-in before extra");
            p.All = true;
            rules = SplitProfiles(p);
            Check(rules[3].Contains("=m.youtube.com ") && rules[4].Contains("=youtube.com,") &&
                !rules[5].Contains("--hostlist") && !rules[6].Contains("--hostlist"), "custom before blanket rule");
        }

        private static void ProtocolOptions()
        {
            var p = new Preset("Test", true, true, 0) { Rules = "12 example.org" };
            p.Set(0, Catalog.Encode(15));
            var variants = new HashSet<string>();
            string[] previous = {
                "multisplit:pos=host+1", "multisplit:pos=midsld", "multisplit:pos=2", null,
                "multidisorder:pos=host+1", "multidisorder:pos=method+2,host+1",
                "multisplit:pos=1,method+2,host+1,sld+1", "multisplit:pos=1,3,5,7"
            };
            Check(Catalog.HttpNames.Length >= 16, "HTTP catalog");
            for (int i = 0; i < Catalog.HttpNames.Length; i++)
            {
                if (i < previous.Length) Check(Catalog.HttpSetting(i) == previous[i], "stable HTTP index " + i);
                p.Http = i;
                string cmd = Profiles.Build(p);
                Check(variants.Add(cmd), "HTTP variant " + i);
                Check(i == 3 ? cmd.Contains("--wf-tcp-out=443 ") && !cmd.Contains("http") :
                    cmd.Contains("--payload=http_req --lua-desync=" + Catalog.HttpSetting(i)), "HTTP mode " + i);
            }
            p.Http = 0;
            int[] repeats = { 3, 1, 5, 2, 4, 6 };
            Check(Catalog.UdpNames.Length == repeats.Length, "QUIC catalog");
            for (int i = 0; i < repeats.Length; i++)
            {
                p.Udp = i;
                Check(Profiles.Build(p).EndsWith("fake:blob=fake_default_quic:repeats=" + repeats[i]), "QUIC " + i);
            }
            Check(!Profiles.Build(p).Contains("--out-range"), "unlimited by default");
            foreach (int n in new[] { 1, 32 })
            {
                p.Limit = n;
                var profiles = SplitProfiles(p);
                Check(profiles.Length == 6 && profiles.Take(2).All(r => !r.Contains("--out-range")) &&
                    profiles.Skip(2).All(r => r.Contains("--out-range=-d" + n + " --payload=")),
                    "outgoing data limit per active profile " + n);
            }
        }

        private static void Orchestra()
        {
            Check(Profiles.NormalizeOrchestra(null) == "" && Profiles.NormalizeOrchestra("") == "",
                "orchestra disabled by default");
            Check(Profiles.NormalizeOrchestra(" 0, 27,\t11, 12 ") == "0,27,11,12", "keep strategy order");
            foreach (string input in new[] {
                "1", " ", ",", "0,", "1,,2", ",1,2", "2,2", "02,2", "2,-1", "0,+2", "1,2.0", "0,１",
                "0,1\0", "1,2\n", "0,2:final", "1,2 --new", "0,@file", "0,4294967296",
                "3," + Catalog.Names.Length, string.Join(",", Enumerable.Range(0, 13)), new string('0', 4097) + ",1"
            }) Reject<ArgumentException>(() => Profiles.NormalizeOrchestra(input), "invalid orchestra");

            var p = new Preset("Test", false, true, 11) {
                Orchestra = "0,27,11,12", Rules = "7 gateway.discord.gg", Exclude = "ignore.org",
                Extra = "example.org", Apps = "chrome.exe", OnlyApps = true, Limit = 1
            };
            p.Set(3, Catalog.Encode(11)); // Same as the global strategy, but explicitly pinned.
            p.Set(6, '-');
            string[] profiles = SplitProfiles(p);
            Check(profiles.Length == 9 && profiles[0].Contains("--wf-tcp-in=443 ") &&
                profiles[0].Contains("--lua-init=@zapret-auto.lua --lua-init=@z3-events.lua") &&
                profiles[0].EndsWith("--filter-applist=vpn") && profiles[1] == "--filter-app-status=unknown" &&
                profiles[2] == "--filter-applist=custom --filter-applist-neg=1" &&
                profiles[3] == "--hostlist-domains=ignore.org,github.com", "orchestra after exclusions");
            Check(profiles[4].Contains("--hostlist-domains=gateway.discord.gg ") &&
                profiles[4].Contains(Catalog.TlsSetting(7)) && profiles[5].Contains("--hostlist-domains=discord.com,") &&
                profiles[5].Contains(Catalog.TlsSetting(11)) && !profiles[5].Contains("gateway.discord.gg"),
                "custom rules before fixed services including same index");
            Check(profiles[6].StartsWith("--filter-tcp=80,443 --filter-l7=http ") &&
                profiles[6].EndsWith("--out-range=-d1 --payload=http_req --lua-desync=" + Catalog.HttpSetting(0)) &&
                profiles[8].StartsWith("--filter-udp=443 --filter-l7=quic ") &&
                profiles.Count(s => s.Contains("z3_circular") || s.Contains(":strategy=")) == 1,
                "HTTP and QUIC independent of HTTPS rotation");
            string tls = profiles[7];
            Check(tls.StartsWith("--filter-tcp=443 --filter-l7=tls --hostlist-domains=") &&
                tls.Contains("example.org") && !tls.Contains("discord.com") && !tls.Contains("github.com") &&
                tls.Contains("--out-range=-s34228 --in-range=-s5556 --lua-desync=z3_circular:reqhost:fails=2 " +
                    "--in-range=x --out-range=-d1 --payload=tls_client_hello "), "bounded detector and client actions");
            string expected = string.Join(" ", new[] { 0, 27, 11, 12 }.Select((id, i) =>
                "--lua-desync=" + Catalog.TlsSetting(id) + ":strategy=" + (i + 1)));
            Check(tls.EndsWith(expected), "contiguous one-based strategy tags in selected order");

            p.All = true;
            p.Http = 3;
            p.Quic = false;
            p.Orchestra = string.Join(",", Enumerable.Range(36, 12));
            for (int n = 1; n <= 5; n++)
            {
                p.Threshold = n;
                string cmd = Profiles.Build(p);
                Check(cmd.Contains("--wf-tcp-out=443 --wf-tcp-in=443 ") &&
                    cmd.Contains("z3_circular:reqhost:fails=" + n + " ") &&
                    cmd.EndsWith(Catalog.TlsSetting(47) + ":strategy=12") &&
                    !cmd.Contains(":reset") && !cmd.Contains("--debug") && !cmd.Contains("http"),
                    "12 candidates, explicit threshold " + n);
            }
            p = Selection();
            p.Set(1, '0');
            p.Orchestra = "0,27";
            string fixedOnly = Profiles.Build(p);
            Check(!fixedOnly.Contains("--wf-tcp-in") && !fixedOnly.Contains("z3_circular") &&
                !fixedOnly.Contains("zapret-auto") && !fixedOnly.Contains("z3-events"),
                "no inbound capture when all enabled sites are pinned");
        }

        private const string AllVoiceApps = "chrome.exe,msedge.exe,firefox.exe,brave.exe,browser.exe," +
            "opera.exe,discord.exe,discordptb.exe,discordcanary.exe,vesktop.exe";

        private static void Voice()
        {
            Check(Profiles.NormalizeVoiceApps(null) == "chrome.exe" &&
                Profiles.NormalizeVoiceApps("") == "chrome.exe" &&
                Profiles.NormalizeVoiceApps("Discord.exe FIREFOX.EXE,discord.exe") == "discord.exe,firefox.exe" &&
                Profiles.NormalizeVoiceApps(AllVoiceApps) == AllVoiceApps, "voice process whitelist and defaults");
            foreach (string name in new[] { " ", ",", "unknown.exe", "CHROME.EXE,app.exe", "openvpn.exe", "svc.exe",
                "@list.exe", @"C:\chrome.exe", "chrome.exe --new", "discord.exe\0", "chromе.exe", "chrome*.exe" })
                Reject<ArgumentException>(() => Profiles.NormalizeVoiceApps(name), "voice process " + name);

            var p = new Preset("Test", true, false, 0);
            string off = Profiles.Build(p);
            Check(!off.Contains("udp") && !off.Contains("voice") && !off.Contains("z3-events") &&
                !off.Contains("--wf-raw") && !off.Contains("zapret-auto"), "legacy web has no voice hooks");
            int[] repeats = { 0, 4, 1, 6 };
            Check(Catalog.VoiceNames.Length == repeats.Length && Catalog.VoiceSetting(0) == null, "voice catalog");
            for (int mode = 1; mode < repeats.Length; mode++)
            {
                p.Voice = mode;
                string[] rules = SplitProfiles(p);
                string head = rules[0];
                Check(head.Contains("--applist=voice:chrome.exe ") && head.Contains("--lua-init=@z3-events.lua ") &&
                    !head.Contains("zapret-auto") && !head.Contains("--wf-udp") && !head.Contains("--wf-raw=") &&
                    Regex.Matches(head, "--wf-raw-part=\"[^\"]+\"").Count == 3, "signature-only UDP capture " + mode);
                Check(head.Contains("outbound and udp and (udp.DstPort>=3478 and udp.DstPort<=3479") &&
                    head.Contains("inbound and udp and (udp.SrcPort>=3478 and udp.SrcPort<=3479") &&
                    head.Contains("udp.PayloadLength>=20 and udp.Payload32[1]=0x2112A442 and udp.Payload16[0]=0x0001\"") &&
                    head.Contains("udp.PayloadLength>=20 and udp.Payload32[1]=0x2112A442 and udp.Payload16[0]=0x0101\""),
                    "STUN binding request and successful response only");
                Check(head.Contains("outbound and ip and udp and (udp.DstPort>=50000 and udp.DstPort<=50099 or " +
                    "udp.DstPort>=19294 and udp.DstPort<=19344) and udp.PayloadLength=74 and udp.Payload32[0]=0x00010046") &&
                    Enumerable.Range(2, 16).All(i => head.Contains(" and udp.Payload32[" + i + "]=0")),
                    "Discord discovery header and padding");
                Check(rules.Last() == "--filter-applist=voice --filter-udp=3478-3479,19294-19344,50000-50099 " +
                    "--filter-l7=stun,discord --payload=stun,discord_ip_discovery --out-range=-d3 --in-range=-d3 " +
                    "--lua-desync=z3_voice --in-range=x --lua-desync=fake:blob=0x00:repeats=" + repeats[mode] + ":dir=out",
                    "only observer gets replies, outbound voice mode " + mode);
            }
            p.VoiceApps = "Chrome.exe,Discord.exe";
            p.Apps = "chrome.exe";
            p.OnlyApps = true;
            p.Limit = 1;
            p.Quic = true;
            p.Orchestra = "2,5";
            string[] combined = SplitProfiles(p);
            Check(combined[0].Contains("--applist=voice:chrome.exe ") && combined[0].Contains("--wf-udp-out=443 ") &&
                combined[0].Split(new[] { "@z3-events.lua" }, StringSplitOptions.None).Length == 2 &&
                combined[1] == "--filter-app-status=unknown" && combined[2] == "--filter-applist=custom --filter-applist-neg=1" &&
                combined.Single(s => s.StartsWith("--filter-applist=voice")).Contains("--out-range=-d1 ") &&
                combined.Last().StartsWith("--filter-udp=443 --filter-l7=quic "), "allowed processes, observer once, QUIC isolated");
            p.OnlyApps = false;
            Check(Profiles.Build(p).Contains("--applist=voice:discord.exe "), "global process exclusions win");
            p.Apps = p.VoiceApps;
            Check(Profiles.Validate(p) != null, "warn if no voice process remains");
            p = Selection();
            p.Voice = 1;
            p.Quic = true;
            p.Orchestra = "0,1";
            string voiceOnly = Profiles.Build(p);
            Check(voiceOnly.Contains("--filter-applist=voice ") && !voiceOnly.Contains("quic") &&
                !voiceOnly.Contains("tcp") && !voiceOnly.Contains("z3_circular"), "voice-only profile has no web capture");
        }

        private static object SessionMethod(string name, params object[] parameters)
        {
            return typeof(Session).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, parameters);
        }

        private static void CorruptPackets(MemoryMappedFile map)
        {
            using (var view = map.CreateViewAccessor())
            {
                var data = new byte[view.ReadInt32(0)];
                view.ReadArray(sizeof(int), data, 0, data.Length);
                string body = Encoding.UTF8.GetString(data);
                Check(!body.Contains("Private") && !body.Contains("--lua-") && !body.Contains("--wf-") &&
                    !body.Contains(".lua"),
                    "data only, no name or commands in IPC");
                string[] fields = body.Split(new[] { '\n' }, 17);
                Check(fields.Length == 17 && fields[12] == "2" && fields[13] == "chrome.exe,discord.exe" &&
                    fields[14] == "0,27,11,12" && fields[15] == "5", "canonical settings on IPC wire");
                foreach (var bad in new Dictionary<int, string> {
                    { 0, "Z3.1" }, { 1, "true" }, { 2, "2" }, { 3, "2147483648" },
                    { 4, new string('8', Catalog.Items.Length) }, { 5, "a.org --new" }, { 6, "evil.com:80" },
                    { 7, "01" }, { 8, "@file.exe" }, { 9, "-1" }, { 10, "6" }, { 11, "33" },
                    { 12, "4" }, { 13, "chrome.exe,evil.exe" }, { 14, "0, 27,11,12" }, { 15, "6" },
                    { 16, "0 x.org\n--new" }
                })
                {
                    var changed = (string[])fields.Clone();
                    changed[bad.Key] = bad.Value;
                    byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\n", changed));
                    view.Write(0, bytes.Length);
                    view.WriteArray(sizeof(int), bytes, 0, bytes.Length);
                    Reject<InvalidDataException>(() => SessionPacket.Read(map), "tampered IPC field " + bad.Key);
                }
                view.Write(0, data.Length);
                data[data.Length - 1] = 0xff;
                view.WriteArray(sizeof(int), data, 0, data.Length);
                Reject<InvalidDataException>(() => SessionPacket.Read(map), "invalid UTF-8");
                view.Write(0, int.MaxValue);
                Reject<InvalidDataException>(() => SessionPacket.Read(map), "oversized IPC");
                view.Write(0, -1);
                Reject<InvalidDataException>(() => SessionPacket.Read(map), "negative IPC");
                view.Write(0, 7);
                Reject<InvalidDataException>(() => SessionPacket.Read(map), "truncated IPC");
            }
        }

        private static string FullList(string suffix, int prefixLength)
        {
            // 128 entries of 31 characters + 127 commas, adjust the first
            // entry so that the field including its prefix is exactly 4096.
            return string.Join(",", Enumerable.Range(0, 128).Select(i =>
                i.ToString("D3") + new string('a', 28 - suffix.Length + (i == 0 ? 1 - prefixLength : 0)) + suffix));
        }

        private static void PacketBounds(MemoryMappedFile map)
        {
            var p = new Preset("Large", true, true, 31)
            {
                Extra = FullList(".extra.org", 0), Exclude = FullList(".exclude.org", 0),
                Apps = FullList(".exe", 0), Rules = "31 " + FullList(".rules.org", 3),
                Limit = 32, Http = 15, Udp = 5, Voice = 3, VoiceApps = AllVoiceApps,
                Orchestra = string.Join(",", Enumerable.Range(36, 12)), Threshold = 5,
                Map = new string(Catalog.Encode(47), Catalog.Items.Length)
            };
            SessionPacket.Write(map, p);
            Preset read = SessionPacket.Read(map);
            Check(read.Extra.Length == 4096 && read.Exclude.Length == 4096 &&
                read.Apps.Length == 4096 && read.Rules.Length == 4096 &&
                read.VoiceApps == AllVoiceApps && read.Orchestra == p.Orchestra &&
                Profiles.Build(p) == Profiles.Build(read), "complete maximum-size UTF-8 packet");

            p.All = false;
            for (int i = 0; i < p.Map.Length; i++) p.Set(i, Catalog.Encode(i));
            Check(Profiles.Validate(p) != null, "Windows command too long when all lists are expanded");
            Reject<InvalidDataException>(() => SessionPacket.Write(map, p), "validate before IPC write");
        }

        private static void Ipc()
        {
            Guid sessionId = Guid.NewGuid(); string prefix = SessionPacket.Prefix(sessionId);
            var p = new Preset("Private", false, true, 6)
            {
                Extra = "пример.рф", Exclude = "discord.com", Apps = "Chrome.exe\r\nFoo.exe,chrome.exe",
                OnlyApps = true, Rules = "12 a.org, A.org\r\n31 пример.рф", Http = 5, Udp = 1, Limit = 16,
                Voice = 2, VoiceApps = "Chrome.exe, Discord.exe", Orchestra = "0, 27, 11, 12", Threshold = 5
            };
            p.Set(1, '4');
            p.Set(7, Catalog.Encode(29));
            using (var user = WindowsIdentity.GetCurrent())
            using (var map = (MemoryMappedFile)SessionMethod("NewMap", prefix + ".preset", user.User))
            {
                var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                var acl = map.GetAccessControl();
                var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier))
                    .Cast<AccessRule<MemoryMappedFileRights>>().ToArray();
                Check(acl.AreAccessRulesProtected && rules.Length == 2 &&
                    rules.Any(r => r.IdentityReference == administrators && r.Rights == MemoryMappedFileRights.Read),
                    "read-only IPC grant to elevated account");
                SessionPacket.Write(map, p);
                Preset read = SessionPacket.Read(map);
                Check(read.Name != p.Name && Profiles.Build(read) == Profiles.Build(p), "IPC round trip");
                Check(read.Map == p.Map && read.Apps == "chrome.exe,foo.exe" && read.Voice == 2 &&
                    read.VoiceApps == "chrome.exe,discord.exe" && read.Orchestra == "0,27,11,12" && read.Threshold == 5 &&
                    read.Rules == "12 a.org\n31 xn--e1afmkfd.xn--p1ai", "canonical UTF-8 snapshot");
                CorruptPackets(map);
                PacketBounds(map);
                var legacy = new Preset("Legacy", true, false, 0);
                SessionPacket.Write(map, legacy);
                Check(Profiles.Build(legacy) == Profiles.Build(SessionPacket.Read(map)), "3.0 profile through IPC");

                using (var stop = (EventWaitHandle)SessionMethod("NewEvent", prefix + ".stop", user.User,
                    EventWaitHandleRights.Synchronize))
                using (var ready = (EventWaitHandle)SessionMethod("NewEvent", prefix + ".ready", user.User,
                    EventWaitHandleRights.Modify))
                {
                    if (Environment.GetEnvironmentVariable("Z3_TEST_IPC") == "1")
                    {
                        SessionPacket.Write(map, p);
                        using(var child = new Child(Assembly.GetExecutingAssembly().Location, "--ipc " + sessionId.ToString("N")))
                        {
                            Check(child.Exited(6000), "IPC timeout");
                            Check(child.ExitCode == 0, "IPC child exit " + child.ExitCode);
                            Check(ready.WaitOne(0), "IPC ready event");
                            ready.Reset();
                        }
                    }
                    Check(stop.GetAccessControl().AreAccessRulesProtected &&
                        ready.GetAccessControl().AreAccessRulesProtected, "private events");
                    Check(!stop.WaitOne(0) && !ready.WaitOne(0), "initial events");
                    Check(stop.Set() && stop.WaitOne(0) && ready.Set() && ready.WaitOne(0), "event signals");
                }
            }

            // Only paths guaranteed to finish before launching a worker are exercised.
            var states = new List<Phase>();
            var cancelled = new Session(p, (state, text) => states.Add(state));
            cancelled.RequestStop();
            cancelled.Run();
            cancelled.RequestStop();
            Check(states.SequenceEqual(new[] { Phase.Off }), "early cancellation");
            var invalid = Selection();
            var session = new Session(invalid, (state, text) => states.Add(state));
            invalid.All = true;
            session.Run();
            Check(states.SequenceEqual(new[] { Phase.Off, Phase.Error }), "immutable snapshot, one final state");
        }

        private static void Staging()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string source = Directory.CreateDirectory(Path.Combine(root, "fixture")).FullName;
            string target = Directory.CreateDirectory(Path.Combine(root, "copy")).FullName;
            string[] names = { "winws2.exe", "WinDivert64.sys", "WinDivert.dll", "cygwin1.dll",
                "zapret-lib.lua", "zapret-antidpi.lua", "zapret-auto.lua" };
            try
            {
                foreach (string name in names)
                {
                    string path = Path.Combine(source, name);
                    File.WriteAllText(path, "inert fixture for " + name);
                    using (var sha = SHA256.Create())
                        Payload.Files.Add(name, BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""));
                }
                File.WriteAllText(Path.Combine(source, "extra.lua"), "ignored");
                Worker.Stage(source, target);
                Check(Directory.GetFiles(target).Length == 7 &&
                    names.All(n => File.ReadAllText(Path.Combine(target, n)) == "inert fixture for " + n), "verified files only");
                Reject<IOException>(() => Worker.Stage(source, target), "cannot overwrite staged files");
                File.Delete(Path.Combine(target, names[0]));
                File.WriteAllText(Path.Combine(source, names[0]), "changed");
                Reject<InvalidDataException>(() => Worker.Stage(source, target), "tampered file");
                Check(!File.Exists(Path.Combine(target, names[0])), "verify before copy");
            }
            finally
            {
                foreach (string name in names)
                {
                    File.Delete(Path.Combine(source, name));
                    File.Delete(Path.Combine(target, name));
                }
                File.Delete(Path.Combine(source, "extra.lua"));
                Directory.Delete(source);
                Directory.Delete(target);
            }
        }

        // Simulate only the nested Windows job requested by winws2, inside our own
        // test process. No engine, Lua, driver or network access is involved.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr job, int type, byte[] info, int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")]
        private static extern int GetProcessId(IntPtr handle);

        private static int NestedJob()
        {
            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return Marshal.GetLastWin32Error();
            try
            {
                var limits = new byte[64]; // JOBOBJECT_BASIC_LIMIT_INFORMATION, x64
                limits[16] = 8; // JOB_OBJECT_LIMIT_ACTIVE_PROCESS
                limits[40] = 1;
                var restrictions = BitConverter.GetBytes(0xff); // JOBOBJECT_BASIC_UI_RESTRICTIONS
                using (var self = Process.GetCurrentProcess())
                    if (!SetInformationJobObject(job, 2, limits, limits.Length) ||
                        !SetInformationJobObject(job, 4, restrictions, restrictions.Length) ||
                        !AssignProcessToJobObject(job, self.Handle))
                        return Marshal.GetLastWin32Error();
                return 0;
            }
            finally { CloseHandle(job); }
        }

        public static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--ipc")
            {
                string prefix = SessionPacket.Prefix(Guid.ParseExact(args[1],"N"));
                using(var stop = EventWaitHandle.OpenExisting(prefix + ".stop", EventWaitHandleRights.Synchronize))
                using(var ready = EventWaitHandle.OpenExisting(prefix + ".ready", EventWaitHandleRights.Modify))
                using(var map = MemoryMappedFile.OpenExisting(prefix + ".preset", MemoryMappedFileRights.Read))
                {
                    var p = SessionPacket.Read(map);
                    if (p.Strategy != 6 || p.Map[1] != '4' || p.Exclude != "discord.com" || stop.WaitOne(0) ||
                        Catalog.Decode(p.Map[7]) != 29 || !p.OnlyApps || p.Apps != "chrome.exe,foo.exe" ||
                        p.Voice != 2 || p.VoiceApps != "chrome.exe,discord.exe" ||
                        p.Orchestra != "0,27,11,12" || p.Threshold != 5 ||
                        p.Http != 5 || p.Udp != 1 || p.Limit != 16 ||
                        p.Rules != "12 a.org\n31 xn--e1afmkfd.xn--p1ai") return 3;
                    return ready.Set()?0:4;
                }
            }
            if (args.Length == 1 && args[0] == "--observer")
            {
                Console.Error.WriteLine("ignored");
                Console.Error.WriteLine("LUA: Z3|3|3|2");
                Console.Error.WriteLine("LUA: Z3|5|-1|0");
                Console.Error.WriteLine("LUA: Z3|5|secret|0");
                Console.Error.WriteLine("LUA: Z3|5|0|0");
                Console.Error.WriteLine("LUA: Z3|1|0|30");
                return 0;
            }
            if (args.Length == 1 && args[0] == "--nested-job") return NestedJob();
            if (args.Length == 1 && args[0] == "--wait")
            {
                Thread.Sleep(15000);
                return 0;
            }
            Check(IntPtr.Size == 8, "x64 test host");
            foreach (var pair in new Dictionary<string, int>
            {
                { "BasicLimits", 64 }, { "ExtendedLimits", 144 },
                { "StartupInfo", 104 }, { "ProcessInformation", 24 }
            })
                Check(Marshal.SizeOf(typeof(Child).GetNestedType(pair.Key, BindingFlags.NonPublic)) == pair.Value,
                    "x64 " + pair.Key);
            string owned=@"C:\Program Files\Zapret3-fixture";
            Check(Worker.OwnDriver(owned,@"\??\C:\Program Files\Zapret3-fixture\WinDivert64.sys",1),"driver from our test workspace");
            Check(!Worker.OwnDriver(owned,@"C:\Program Files\Other\WinDivert64.sys",1),"preserve unrelated driver");
            Check(!Worker.OwnDriver(owned,@"C:\Program Files\Zapret3-fixture\WinDivert64.sys",0),"never stop persistent driver");
            Check(!Worker.OwnDriver(owned,null,1),"missing driver");
            int heard = 0;
            using(var child=new Child(Assembly.GetExecutingAssembly().Location,"--observer",line=>{
                int type,group,choice;
                if(Metrics.Parse(line,new[]{0,27},out type,out group,out choice)){
                    if(type==3 && group==3 && choice==27)Interlocked.Increment(ref heard);
                    else if(type==5 && group==-1 && choice==0)Interlocked.Increment(ref heard);
                    else Interlocked.Add(ref heard,100);
                }
            })){
                Check(child.Exited(6000),"observer test timeout");
            }
            Check(heard==2,"read only numeric events from the engine pipe");
            Domains();
            Rules();
            Strategies();
            AppLists();
            DomainRules();
            ProtocolOptions();
            Orchestra();
            Voice();
            Ipc();
            Staging();
            using (var child = new Child(Assembly.GetExecutingAssembly().Location, "--nested-job"))
            {
                Check(child.Exited(6000), "nested Windows job timeout");
                Check(child.ExitCode == 0, "nested Windows job failed, code " + child.ExitCode);
            }
            using (var child = new Child(Assembly.GetExecutingAssembly().Location, "--wait"))
            {
                Check(!child.Exited(200), "child alive before closing job");
                var handle = (IntPtr)typeof(Child).GetField("process",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(child);
                using (var process = Process.GetProcessById(GetProcessId(handle)))
                {
                    Check(!process.HasExited, "child process is accessible");
                    child.Dispose();
                    Check(process.WaitForExit(3000), "child terminated on job close");
                }
            }
            Console.WriteLine("OK: {0} offline runtime checks", passed);
            return 0;
        }
    }
}
