using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;

namespace Z3
{
    // One session per launch. Run on a background STA for ShellExecute/UAC.
    // RequestStop is safe on the UI thread, including during UAC and after completion.
    internal sealed class Session
    {
        private readonly Preset preset;
        private readonly Action<Phase, string> report;
        private volatile bool cancelled;
        private volatile EventWaitHandle stop;

        public Session(Preset snapshot, Action<Phase, string> report)
        {
            if (report == null) throw new ArgumentNullException("report");
            this.preset = snapshot == null ? null : snapshot.Copy();
            this.report = report;
        }

        public void RequestStop()
        {
            cancelled = true;
            var signal = stop;
            if (signal == null) return;
            try { signal.Set(); }
            catch (ObjectDisposedException) { } // The worker has already exited.
        }

        public void Run()
        {
            string fault = null;
            try
            {
                if (cancelled) return;
                fault = Profiles.Validate(preset);
                if (fault == null) fault = Launch();
            }
            catch (Win32Exception ex)
            {
                // A Windows error number is not a worker exit code.
                fault = ex.NativeErrorCode == 1223
                    ? "Запуск отменён в окне Windows."
                    : "Windows не смогла запустить сетевой модуль. Код " + ex.NativeErrorCode + ".";
            }
            catch (UnauthorizedAccessException) { fault = Error(19); }
            catch (IOException) { fault = "Не удалось открыть Zapret3.Core.exe. Проверь файлы приложения."; }
            catch (Exception) { fault = "Не удалось открыть сеанс. Проверь права и файлы приложения."; }
            finally
            {
                stop = null;
                if (cancelled && fault != StopTimeout) fault = null;
                report(fault == null ? Phase.Off : Phase.Error, fault ?? "");
            }
        }

        private string Launch()
        {
            string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Zapret3.Core.exe");
            if (file.StartsWith(@"\\", StringComparison.Ordinal) ||
                (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0 || File.Exists(file + ".config"))
                return "Распакуй исходную сборку «Запрет 3» в отдельную локальную папку.";

            // Keep the verified image open without write or delete sharing through ShellExecute.
            using (var locked = File.OpenRead(file))
            using (var sha = SHA256.Create())
            {
                if (BitConverter.ToString(sha.ComputeHash(locked)).Replace("-", "") != Stamp.Hash)
                    return "Контрольная сумма Zapret3.Core.exe не совпала. Распакуй сборку заново.";
                if (cancelled) return null;

                Guid id = Guid.NewGuid();
                string prefix = SessionPacket.Prefix(id);
                using (var user = WindowsIdentity.GetCurrent())
                using (var map = NewMap(prefix + ".preset", user.User))
                using (var quit = NewEvent(prefix + ".stop", user.User, EventWaitHandleRights.Synchronize))
                using (var ready = NewEvent(prefix + ".ready", user.User, EventWaitHandleRights.Modify))
                using (var self = Process.GetCurrentProcess())
                {
                    stop = quit;
                    SessionPacket.Write(map, preset);
                    if (cancelled) return null;

                    var info = new ProcessStartInfo(file,
                        self.Id.ToString(CultureInfo.InvariantCulture) + " " + id.ToString("N"))
                    {
                        WorkingDirectory = Environment.SystemDirectory,
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (var worker = Process.Start(info))
                    {
                        if (worker == null) return Error(18);
                        try { return Monitor(worker, quit, ready); }
                        finally { quit.Set(); }
                    }
                }
            }
        }

        private const string StopTimeout = "Ядро не подтвердило остановку. Проверь процессы Zapret3.Core и winws2.";
        private string Monitor(Process worker, EventWaitHandle quit, EventWaitHandle ready)
        {
            var elapsed = Stopwatch.StartNew();
            bool running = false, stopping = false;
            string fault = null;
            while (!worker.WaitForExit(120))
            {
                if (stopping)
                {
                    if (elapsed.ElapsedMilliseconds > 12000) return StopTimeout;
                    continue;
                }
                if (!running && !cancelled && ready.WaitOne(0))
                {
                    running = true;
                    report(Phase.Running, "");
                }
                if (!running && elapsed.ElapsedMilliseconds >= 30000)
                    fault = "Ядро не подтвердило запуск за 30 секунд. Проверь журнал защиты Windows.";
                if (cancelled || fault != null)
                {
                    quit.Set();
                    stopping = true;
                    elapsed.Restart();
                }
            }
            return fault ?? (cancelled ? null : Error(worker.ExitCode));
        }

        // Grant only this user and the elevated account access, even if UAC switches users.
        private static readonly SecurityIdentifier Admins =
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

        private static MemoryMappedFile NewMap(string name, SecurityIdentifier user)
        {
            var acl = new MemoryMappedFileSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(user,
                MemoryMappedFileRights.FullControl, AccessControlType.Allow));
            acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(Admins,
                MemoryMappedFileRights.Read, AccessControlType.Allow));
            return MemoryMappedFile.CreateNew(name, SessionPacket.Capacity, MemoryMappedFileAccess.ReadWrite,
                MemoryMappedFileOptions.None, acl, HandleInheritability.None);
        }

        private static EventWaitHandle NewEvent(string name, SecurityIdentifier user, EventWaitHandleRights rights)
        {
            var acl = new EventWaitHandleSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new EventWaitHandleAccessRule(user,
                EventWaitHandleRights.FullControl, AccessControlType.Allow));
            acl.AddAccessRule(new EventWaitHandleAccessRule(Admins, rights, AccessControlType.Allow));
            bool created;
            var handle = new EventWaitHandle(false, EventResetMode.ManualReset, name, out created, acl);
            if (created) return handle;
            handle.Dispose();
            throw new InvalidOperationException();
        }

        internal static string Error(int code)
        {
            switch (code)
            {
                case 10: return "Сеанс уже закрыт или профиль повреждён. Открой «Запрет 3» заново.";
                case 11: return "Для сетевого модуля нужны права администратора.";
                case 12: return "Уже запущен другой Zapret или GoodbyeDPI. Сначала останови его.";
                case 13: return "Не удалось подготовить ядро. Проверь папку engine и свободное место.";
                case 14: return "Ядро не прошло проверку запуска. Проверь файлы сборки и доступность WinDivert.";
                case 15: return "Ядро не запустилось. Проверь WinDivert и другие сетевые фильтры.";
                case 16: return "Ядро неожиданно остановилось. Можно запустить снова.";
                case 17: return "Пропала связь с окном приложения. Открой «Запрет 3» заново.";
                case 18: return "Windows не смогла запустить ядро. Проверь журнал защиты Windows.";
                case 19: return "Windows запретила доступ к файлам или объектам сеанса.";
                case 20: return "Ошибка сетевого модуля. Перезапусти приложение.";
                case 21: return "Контрольные суммы файлов в папке engine не совпали. Распакуй сборку заново.";
                default: return "Сетевой модуль завершился с кодом " + code + ". Перезапусти приложение.";
            }
        }
    }
}
