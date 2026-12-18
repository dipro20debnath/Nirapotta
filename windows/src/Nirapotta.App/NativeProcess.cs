using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nirapotta.App;

/// <summary>A process's program file, and stopping the processes that run a given file.</summary>
internal static partial class NativeProcess
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint Terminate = 0x0001;
    private const uint Synchronize = 0x00100000;
    private const int ProcessCommandLineInformation = 60; // Windows 8.1 and later
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    /// <summary>The full path of the program a process runs; null when it has exited or Windows does not say.</summary>
    public static string? ImagePath(uint pid)
    {
        var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var buffer = new char[1024];
            var size = (uint)buffer.Length;
            return QueryFullProcessImageName(process, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <summary>When a process started (FILETIME, UTC); null when it has exited or Windows does not say.</summary>
    public static long? StartedAt(uint pid)
    {
        var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            return StartedAt(process);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static long? StartedAt(IntPtr process) =>
        GetProcessTimes(process, out var created, out _, out _, out _) ? created : null;

    /// <summary>
    /// A process's full command line, as it was started (decision 042); null when it has exited
    /// or is protected. Needs only "limited information" access, like Task Manager's column.
    /// </summary>
    public static unsafe string? CommandLineOf(uint pid)
    {
        var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var status = NtQueryInformationProcess(process, ProcessCommandLineInformation, IntPtr.Zero, 0, out var needed);
            if (status != StatusInfoLengthMismatch || needed <= 0 || needed > 1 << 20)
            {
                return null;
            }
            var buffer = Marshal.AllocHGlobal(needed);
            try
            {
                if (NtQueryInformationProcess(process, ProcessCommandLineInformation, buffer, needed, out _) != 0)
                {
                    return null;
                }
                // UNICODE_STRING { ushort Length (bytes); ushort MaximumLength; char* Buffer }, the text in the same block.
                var length = *(ushort*)buffer;
                var text = *(IntPtr*)(buffer + IntPtr.Size);
                return length == 0 || text == IntPtr.Zero ? "" : Marshal.PtrToStringUni(text, length / 2);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    public enum StopOneResult
    {
        Stopped,

        /// <summary>It has already exited (or its id now belongs to another process, which is left alone).</summary>
        Gone,

        /// <summary>Windows did not let us end it (running as Administrator or as Windows itself).</summary>
        Refused,
    }

    /// <summary>
    /// Ends exactly one process (decision 042): the one with this id that started at this moment
    /// and runs this program. A process id reused by another program is never touched.
    /// </summary>
    public static StopOneResult StopOne(int pid, long started, string image)
    {
        if (pid <= 4 || pid == Environment.ProcessId)
        {
            return StopOneResult.Gone;
        }
        var process = OpenProcess(QueryLimitedInformation | Terminate | Synchronize, false, (uint)pid);
        if (process == IntPtr.Zero)
        {
            // Not there, or there but closed to us: tell the two apart with the weaker access.
            return Marshal.GetLastPInvokeError() == 5 && Same((uint)pid, started, image) ? StopOneResult.Refused : StopOneResult.Gone;
        }
        try
        {
            if (StartedAt(process) != started || !string.Equals(ImagePath((uint)pid), image, StringComparison.OrdinalIgnoreCase))
            {
                return StopOneResult.Gone;
            }
            if (!TerminateProcess(process, 1))
            {
                return Marshal.GetLastPInvokeError() == 5 ? StopOneResult.Refused : StopOneResult.Gone;
            }
            _ = WaitForSingleObject(process, 3000); // ended either way; this only waits for it to be gone
            return StopOneResult.Stopped;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static bool Same(uint pid, long started, string image) =>
        StartedAt(pid) == started && string.Equals(ImagePath(pid), image, StringComparison.OrdinalIgnoreCase);

    /// <param name="Stopped">Processes that ran the file and were ended.</param>
    /// <param name="Refused">Processes that ran the file but Windows did not let us end (another user's, or running as Administrator).</param>
    public sealed record StopResult(int Stopped, int Refused);

    /// <summary>
    /// Ends every process whose program is exactly this file, with the user's own rights (the
    /// same as Task Manager's "End task" without elevation). Never this app itself.
    /// </summary>
    public static StopResult StopAll(string path)
    {
        int stopped = 0, refused = 0;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id == Environment.ProcessId || p.Id is 0 or 4 || !string.Equals(ImagePath((uint)p.Id), path, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    p.Kill();
                    p.WaitForExit(3000);
                    stopped++;
                }
                catch (Win32Exception)
                {
                    refused++;
                }
                catch (InvalidOperationException)
                {
                    stopped++; // it exited on its own meanwhile
                }
            }
        }
        return new StopResult(stopped, refused);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(IntPtr process, uint flags, [Out] char[] name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(IntPtr process, uint exitCode);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryInformationProcess(IntPtr process, int infoClass, IntPtr info, int length, out int returnLength);
}
