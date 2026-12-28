using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;

[assembly: AssemblyTitle("Запрет 3 — сетевой модуль")]
[assembly: AssemblyProduct("Запрет 3")]
[assembly: AssemblyVersion("3.0.0.0")]

namespace Z3
{
    internal static class Worker
    {
        private static readonly string[] EngineFiles =
        {
            "winws2.exe", "WinDivert64.sys", "WinDivert.dll", "cygwin1.dll",
            "zapret-lib.lua", "zapret-antidpi.lua"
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
                        {
                            string command;
                            try
                            {
                                using (var map = MemoryMappedFile.OpenExisting(prefix + ".preset", MemoryMappedFileRights.Read))
                                    command = Profiles.Build(SessionPacket.Read(map));
                            }
                            catch (InvalidDataException) { return 10; }
                            catch (FileNotFoundException) { return 17; }

                            return Run(parent, quit, ready, command, Path.Combine(dir, "engine"));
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

        private static int Run(Process parent, EventWaitHandle quit, EventWaitHandle ready, string command, string source)
        {
            Func<bool> stopping = () => quit.WaitOne(0) || parent.HasExited;
            if (stopping()) return 0;
            if (Conflict()) return 12;
            string root = CreateWorkspace();
            try
            {
                Stage(source, root);
                if (stopping()) return 0;
                string file = Path.Combine(root, "winws2.exe");

                // This engine mode validates Lua without intercepting packets. It still
                // initializes WinDivert on Windows, so only run it after explicit launch.
                using (var check = new Child(file, "--intercept=0 " + command))
                {
                    var clock = Stopwatch.StartNew();
                    while (!check.Exited(120))
                    {
                        if (stopping()) return 0;
                        if (clock.ElapsedMilliseconds >= 12000) return 14;
                    }
                    if (check.ExitCode != 0) return 14;
                }

                if (stopping()) return 0;
                if (Conflict()) return 12;
                using (var child = new Child(file, command))
                {
                    var clock = Stopwatch.StartNew();
                    bool announced = false;
                    while (!child.Exited(150))
                    {
                        if (stopping()) return 0;
                        if (!announced && clock.ElapsedMilliseconds >= 1350)
                        {
                            if (!ready.Set()) return 17;
                            announced = true;
                        }
                    }
                    return announced ? 16 : 15;
                }
            }
            finally { Cleanup(root); }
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

        private static void Cleanup(string root)
        {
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
