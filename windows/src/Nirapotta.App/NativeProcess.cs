using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nirapotta.App;

/// <summary>A process's program file, and stopping the processes that run a given file.</summary>
internal static partial class NativeProcess
{
    private const uint QueryLimitedInformation = 0x1000;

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
}
