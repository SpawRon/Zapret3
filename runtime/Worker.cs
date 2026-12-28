using System;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Text;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;

[assembly: AssemblyTitle("Запрет 3 — сетевой модуль")]
[assembly: AssemblyProduct("Запрет 3")]
[assembly: AssemblyVersion("3.3.0.0")]

namespace Z3
{
    internal static class Worker
    {
        private static readonly string[] EngineFiles =
        {
            "winws2.exe", "WinDivert64.sys", "WinDivert.dll", "cygwin1.dll",
            "zapret-lib.lua", "zapret-antidpi.lua", "zapret-auto.lua"
        };

        // Exit codes are translated by Session.Error in the unelevated application.
        private static int Main(string[] args)
        {
            int pid;
            Guid id;
            if (args.Length != 2 || !int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) ||
                pid <= 0 || !Guid.TryParseExact(args[1], "N", out id) || id == Guid.Empty) return 10;

            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                    if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 11;

                bool first;
                using (var mutex = new Mutex(false, @"Global\Zapret3.Core.3", out first))
                {
                    if (!first) return 12;
                    string prefix = SessionPacket.Prefix(id);
                    using (var parent = Process.GetProcessById(pid))
                    using (var self = Process.GetCurrentProcess())
                    {
                        string dir = AppDomain.CurrentDomain.BaseDirectory;
                        if (parent.SessionId != self.SessionId || parent.HasExited ||
                            !string.Equals(parent.MainModule.FileName, Path.Combine(dir, "Zapret3.exe"),
                                StringComparison.OrdinalIgnoreCase)) return 10;

                        using (var quit = EventWaitHandle.OpenExisting(prefix + ".stop", EventWaitHandleRights.Synchronize))
                        using (var ready = EventWaitHandle.OpenExisting(prefix + ".ready", EventWaitHandleRights.Modify))
                        using (var advance = EventWaitHandle.OpenExisting(prefix + ".next", EventWaitHandleRights.Synchronize))
                        using (var stats = new Metrics(prefix,null))
                        using (var map = MemoryMappedFile.OpenExisting(prefix + ".preset", MemoryMappedFileRights.Read))
                        {
                            return Run(parent, quit, ready, advance, map, stats, Path.Combine(dir, "engine"));
                        }
                    }
                }
            }
            catch (ArgumentException) { return 10; }
            catch (InvalidDataException) { return 21; }
            catch (WaitHandleCannotBeOpenedException) { return 17; }
            catch (Win32Exception) { return 18; }
            catch (UnauthorizedAccessException) { return 19; }
            catch (IOException) { return 13; }
            catch (Exception) { return 20; }
        }

        private static int Run(Process parent, EventWaitHandle quit, EventWaitHandle ready, EventWaitHandle advance, MemoryMappedFile map, Metrics stats, string source)
        {
            Func<bool> stopping = () => quit.WaitOne(0) || parent.HasExited;
            if (stopping()) return 0;
            if (Conflict()) return 12;
            string root = CreateWorkspace();
            try
            {
                Stage(source, root);
                PrepareObserver(root);
                if (stopping()) return 0;
                string file = Path.Combine(root, "winws2.exe");

                while (!stopping())
                {
                    string command;
                    Preset snapshot;
                    try { snapshot=SessionPacket.Read(map); command = Profiles.Build(snapshot); }
                    catch (InvalidDataException) { return 22; }
                    catch (ArgumentException) { return 22; }
                    if (Conflict()) return 12;
                    // WinDivert is initialized even for the non-intercepting Lua check.
                    using (var check = new Child(file, "--intercept=0 " + command))
                    {
                        var timer = Stopwatch.StartNew();
                        while (!check.Exited(120))
                        {
                            if (stopping()) return 0;
                            if (timer.ElapsedMilliseconds >= 12000) return 14;
                        }
                        if (check.ExitCode != 0) return 14;
                    }
                    if (stopping()) return 0;
                    if (Conflict()) return 12;
                    bool restart = false;
                    int[] pool=Metrics.Pool(snapshot.Orchestra);
                    Action<string> publish=null;
                    if(pool.Length>0||snapshot.Voice>0)publish=line=>stats.Write(line,pool);
                    using (var child = new Child(file, command, publish))
                    {
                        var timer = Stopwatch.StartNew();
                        bool announced = false;
                        while (!child.Exited(120))
                        {
                            if (stopping()) return 0;
                            if (!announced && timer.ElapsedMilliseconds >= 1350)
                            {
                                if (!ready.Set()) return 17;
                                announced = true;
                            }
                            if (announced && advance.WaitOne(0)) { restart = true; break; }
                        }
                        if (!restart) return announced ? 16 : 15;
                    }
                    // Dispose waits for the old job to finish before applying a new profile.
                }
                return 0;
            }
            finally { Cleanup(root); }
        }

        internal static void PrepareObserver(string root)
        {
            // The mapping is derived solely from the compiled service catalogue.
            // No domains, code or paths supplied by the user enter this script.
            var script=new StringBuilder("local z3_groups = {\n");
            for(int i=0;i<Catalog.Items.Length;i++)
                foreach(var name in Catalog.Items[i].Hosts.Split(','))
                    script.Append("[\"").Append(name).Append("\"]=")
                        .Append(i.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            script.Append("}\n");
            using(var src=typeof(Worker).Assembly.GetManifestResourceStream("z3-events.lua"))
            {
                if(src==null)throw new InvalidDataException();
                using(var reader=new StreamReader(src,Encoding.UTF8,true))
                    script.Append(reader.ReadToEnd());
            }
            using(var file=new FileStream(Path.Combine(root,"z3-events.lua"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file,new UTF8Encoding(false)))writer.Write(script.ToString());
        }

        private static bool Conflict()
        {
            foreach (string name in new[] { "winws", "winws2", "goodbyedpi" })
            {
                var others = Process.GetProcessesByName(name);
                foreach (var process in others) process.Dispose();
                if (others.Length != 0) return true;
            }
            return false;
        }

        private static string Hash(Stream input)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        }

        internal static void Stage(string source, string root)
        {
            if (source.StartsWith(@"\\", StringComparison.Ordinal) ||
                (File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0 ||
                Payload.Files.Count != EngineFiles.Length) throw new InvalidDataException();

            // Open and verify before copying. The copy comes from the same locked handle,
            // never from a second lookup in the user-writable source directory.
            foreach (string name in EngineFiles)
            {
                string expected;
                string path = Path.Combine(source, name);
                string target = Path.Combine(root, name);
                if (!Payload.Files.TryGetValue(name, out expected) ||
                    (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException();

                using (var input = File.OpenRead(path))
                {
                    if (input.Length > 16 * 1024 * 1024 || Hash(input) != expected)
                        throw new InvalidDataException();
                    input.Position = 0;
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                }
                using (var staged = File.OpenRead(target))
                    if (Hash(staged) != expected) throw new InvalidDataException();
            }
        }

        // CreateDirectoryW is exclusive and receives the protected ACL at creation.
        // Never reuse an existing directory, even if its name happens to match.
        private static string CreateWorkspace()
        {
            string top = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (string.IsNullOrEmpty(top) || !Path.IsPathRooted(top) ||
                top.StartsWith(@"\\", StringComparison.Ordinal) ||
                (File.GetAttributes(top) & FileAttributes.ReparsePoint) != 0) throw new IOException();

            string root = Path.Combine(top, "Zapret3-" + Guid.NewGuid().ToString("N"));
            var acl = new DirectorySecurity();
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            acl.SetOwner(admins);
            acl.SetAccessRuleProtection(true, false);
            foreach (var principal in new[] { admins, system })
                acl.AddAccessRule(new FileSystemAccessRule(principal, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));
            // winws2 lowers its token before Lua initialization. Preserve read/execute
            // for that identity without granting a non-elevated caller write access.
            using (var identity = WindowsIdentity.GetCurrent())
                acl.AddAccessRule(new FileSystemAccessRule(identity.User, FileSystemRights.ReadAndExecute,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));

            var descriptor = GCHandle.Alloc(acl.GetSecurityDescriptorBinaryForm(), GCHandleType.Pinned);
            try
            {
                var attributes = new SecurityAttributes
                {
                    Size = Marshal.SizeOf(typeof(SecurityAttributes)),
                    Descriptor = descriptor.AddrOfPinnedObject()
                };
                if (!CreateDirectory(root, ref attributes)) throw new IOException();
                return root;
            }
            finally { descriptor.Free(); }
        }

        // WinDivert may stay loaded until reboot even after all handles have closed.
        // Never stop a driver from another location or delete an SCM entry.
        internal static bool OwnDriver(string root, string image, int deleted)
        {
            if (deleted != 1 || string.IsNullOrEmpty(image)) return false;
            if (image.StartsWith(@"\??\", StringComparison.Ordinal)) image = image.Substring(4);
            var expected = Path.Combine(root, "WinDivert64.sys");
            return string.Equals(image, expected, StringComparison.OrdinalIgnoreCase);
        }

        [DllImport("advapi32", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern IntPtr OpenSCManager(string machine, string database, uint access);
        [DllImport("advapi32", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern IntPtr OpenService(IntPtr manager, string name, uint access);
        [DllImport("advapi32", SetLastError=true)]
        private static extern bool ControlService(IntPtr service, uint control, [Out] uint[] status);
        [DllImport("advapi32")]
        private static extern bool CloseServiceHandle(IntPtr handle);

        internal static bool ReleaseDriver(string root)
        {
            IntPtr manager=IntPtr.Zero, service=IntPtr.Zero;
            try
            {
                if (Conflict()) return false;
                string path=Path.Combine(root,"WinDivert64.sys");
                if (!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 ||
                    (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0) return false;
                using(var input=File.OpenRead(path))
                    if (Hash(input)!=Payload.Files["WinDivert64.sys"]) return false;
                manager=OpenSCManager(null,null,1); // SC_MANAGER_CONNECT
                if(manager==IntPtr.Zero)return false;
                service=OpenService(manager,"WinDivert",0x20); // SERVICE_STOP only
                if(service==IntPtr.Zero)return false;
                using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDivert"))
                {
                    if(key==null || !OwnDriver(root,key.GetValue("ImagePath") as string,
                        Convert.ToInt32(key.GetValue("DeleteFlag",0))))return false;
                }
                return ControlService(service,1,new uint[7]);
            }
            catch(Exception){return false;}
            finally
            {
                if(service!=IntPtr.Zero)CloseServiceHandle(service);
                if(manager!=IntPtr.Zero)CloseServiceHandle(manager);
            }
        }

        private static void Cleanup(string root)
        {
            ReleaseDriver(root);
            // A driver file can remain busy briefly. Never remove unknown files or recurse.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    foreach (string name in EngineFiles)
                    {
                        try { File.Delete(Path.Combine(root, name)); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    File.Delete(Path.Combine(root,"z3-events.lua"));
                    Directory.Delete(root, false);
                    return;
                }
                catch (DirectoryNotFoundException) { return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (attempt < 3) Thread.Sleep(200);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SecurityAttributes
        {
            public int Size;
            public IntPtr Descriptor;
            public int InheritHandle;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateDirectory(string path, ref SecurityAttributes attributes);
    }
}
