using System;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;

namespace Z3
{
    // One job per invocation, including the offline preflight. Assign while suspended
    // so the engine cannot run outside the job if assignment fails.
    internal sealed class Child : IDisposable
    {
        private const uint KillOnJobClose = 0x2000;
        private const int ExtendedLimitInformation = 9;
        private const uint CreateSuspended = 0x4;
        private const uint CreateUnicodeEnvironment = 0x400;
        private const uint CreateNoWindow = 0x08000000;
        private IntPtr job;
        private IntPtr process;

        private AnonymousPipeServerStream events;
        private Thread reader;

        public Child(string file, string arguments, Action<string> observe=null)
        {
            var info = new ProcessInformation();
            IntPtr environment = IntPtr.Zero;
            try
            {
                job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero) Fail();

                var limits = new ExtendedLimits();
                limits.Basic.Flags = KillOnJobClose;
                if (!SetInformationJobObject(job, ExtendedLimitInformation, ref limits, Marshal.SizeOf(limits)))
                    Fail();

                var startup = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)) };
                if(observe!=null)
                {
                    events=new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable,65536);
                    startup.Flags=0x100; // STARTF_USESTDHANDLES
                    startup.Output=startup.Error=events.ClientSafePipeHandle.DangerousGetHandle();
                    startup.Input=IntPtr.Zero;
                }
                string directory = Path.GetDirectoryName(file);
                var command = new StringBuilder("\"" + file + "\" " + arguments);
                environment = Marshal.StringToHGlobalUni(EnvironmentBlock(directory));
                if (!CreateProcess(file, command, IntPtr.Zero, IntPtr.Zero, observe!=null,
                    CreateSuspended | CreateUnicodeEnvironment | CreateNoWindow,
                    environment, directory, ref startup, out info)) Fail();

                process = info.Process;
                if (!AssignProcessToJobObject(job, process)) Fail();
                if(events!=null)
                {
                    events.DisposeLocalCopyOfClientHandle();
                    reader=new Thread(new ThreadStart(delegate{ReadEvents(observe);}));
                    reader.IsBackground=true;
                    reader.Start();
                }
                if (ResumeThread(info.Thread) == uint.MaxValue) Fail();
            }
            catch
            {
                if (process != IntPtr.Zero) TerminateProcess(process, 1);
                Dispose();
                throw;
            }
            finally
            {
                if (info.Thread != IntPtr.Zero) CloseHandle(info.Thread);
                if (environment != IntPtr.Zero) Marshal.FreeHGlobal(environment);
            }
        }

        // Do not inherit the user's PATH, Lua initialization, Cygwin or Zapret settings.
        // StringToHGlobalUni adds the second NUL required by CreateProcessW.
        private static string EnvironmentBlock(string directory)
        {
            string system = Environment.SystemDirectory;
            string windows = Path.GetDirectoryName(system);
            return "PATH=" + system + ";" + windows + "\0" +
                   "SystemRoot=" + windows + "\0" +
                   "TEMP=" + directory + "\0" +
                   "TMP=" + directory + "\0" +
                   "WINDIR=" + windows + "\0";
        }

        public bool Exited(uint milliseconds)
        {
            uint result = WaitForSingleObject(process, milliseconds);
            if (result == uint.MaxValue) Fail();
            return result == 0;
        }

        public uint ExitCode
        {
            get
            {
                uint code;
                if (!GetExitCodeProcess(process, out code)) Fail();
                return code;
            }
        }

        // Drain locally, accepting only tiny numeric frames with the observer prefix.
        // Never save or forward engine log text to the UI.
        private void ReadEvents(Action<string> observe)
        {
            try
            {
                byte[] bytes=new byte[4096];
                byte[] line=new byte[64]; int used=0, read;
                while((read=events.Read(bytes,0,bytes.Length))>0)
                {
                    for(int i=0;i<read;i++)
                    {
                        byte c=bytes[i];
                        if(c==10)
                        {
                            // winws2 v1.0.9 emits the literal prefix "LUA: " for DLOG_ERR.
                            if(used>=13&&used<line.Length&&line[0]==76&&line[1]==85&&line[2]==65&&
                                line[3]==58&&line[4]==32&&line[5]==90&&line[6]==51&&line[7]==124)
                                observe(Encoding.ASCII.GetString(line,5,used-5));
                            used=0;
                        }
                        else if(c!=13&&used<line.Length)line[used++]=c;
                    }
                }
            }
            catch(IOException){}catch(ObjectDisposedException){}catch(InvalidOperationException){}
        }

        public void Dispose()
        {
            if (job != IntPtr.Zero)
            {
                CloseHandle(job); // Last job handle closes here, even on abrupt worker exit.
                job = IntPtr.Zero;
            }
            if (process != IntPtr.Zero)
            {
                WaitForSingleObject(process, 4000);
                CloseHandle(process);
                process = IntPtr.Zero;
            }
            if(reader!=null&&reader.IsAlive)reader.Join(600);
            if(events!=null)events.Dispose();
        }

        private static void Fail() { throw new Win32Exception(Marshal.GetLastWin32Error()); }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr MinWorkingSet, MaxWorkingSet;
            public uint ActiveLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimits
        {
            public BasicLimits Basic;
            public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, ProcessPeak, JobPeak;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int Size;
            public IntPtr Reserved, Desktop, Title;
            public uint X, Y, Width, Height, Columns, Rows, Attributes, Flags;
            public ushort Show, ReservedSize;
            public IntPtr ReservedBytes, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr Process, Thread;
            public uint ProcessId, ThreadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr handle, int type, ref ExtendedLimits limits, int bytes);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string file, StringBuilder command, IntPtr processSecurity,
            IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string directory,
            ref StartupInfo startup, out ProcessInformation info);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
        [DllImport("kernel32.dll")]
        private static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
