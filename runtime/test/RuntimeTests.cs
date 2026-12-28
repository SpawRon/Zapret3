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

            var commands = new HashSet<string>();
            foreach (int i in Enumerable.Range(0, Catalog.Names.Length))
            {
                p.Strategy = i;
                Check(commands.Add(Profiles.Build(p)), "unique strategy " + i);
            }
            Check(commands.Count == 8, "eight strategies");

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
                a => a.Strategy = -1, a => a.Strategy = 8, a => a.Extra = "bad",
                a => a.Exclude = "#example.org"
            })
            {
                var copy = p.Copy();
                invalid(copy);
                Check(!string.IsNullOrWhiteSpace(Profiles.Validate(copy)), "reject invalid data");
                Reject<ArgumentException>(() => Profiles.Build(copy), "build must validate independently");
            }
        }

        private static object SessionMethod(string name, params object[] parameters)
        {
            return typeof(Session).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, parameters);
        }

        private static void Ipc()
        {
            Guid sessionId = Guid.NewGuid(); string prefix = SessionPacket.Prefix(sessionId);
            var p = new Preset("Private", false, true, 6) { Extra = "пример.рф", Exclude = "discord.com" };
            p.Set(1, '4');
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
                using (var view = map.CreateViewAccessor())
                {
                    view.Write(0, int.MaxValue);
                    Reject<InvalidDataException>(() => SessionPacket.Read(map), "oversized IPC");
                    view.Write(0, -1);
                    Reject<InvalidDataException>(() => SessionPacket.Read(map), "negative IPC");
                    view.Write(0, 7);
                    Reject<InvalidDataException>(() => SessionPacket.Read(map), "truncated IPC");
                }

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
                "zapret-lib.lua", "zapret-antidpi.lua" };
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
                Check(Directory.GetFiles(target).Length == 6 &&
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
                    if (p.Strategy!=6 || p.Map[1]!='4' || p.Exclude!="discord.com" || stop.WaitOne(0)) return 3;
                    return ready.Set()?0:4;
                }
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
            Domains();
            Rules();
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
