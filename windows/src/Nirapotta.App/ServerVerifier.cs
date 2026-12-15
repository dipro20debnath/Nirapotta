using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Nirapotta.App;

/// <summary>
/// Checks that the process holding the pipe is the Nirapotta service before the
/// UI trusts anything it says (threat model S3): the program file of the pipe's server
/// process must be Nirapotta.Service.exe.
/// </summary>
/// <remarks>
/// Runs before every pipe message, every 5 seconds since the real-time watch. It asks Windows
/// for that one process's program file (two calls); <c>Process.ProcessName</c> listed every
/// process on the computer each time, which CI measured as most of the tray's idle CPU.
/// </remarks>
internal static partial class ServerVerifier
{
    private const string ServiceFileName = "Nirapotta.Service.exe";
    private const uint QueryLimitedInformation = 0x1000;

    public static bool IsGenuineService(NamedPipeClientStream pipe)
    {
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid))
        {
            return false;
        }
        var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
        {
            return false; // already exited, or not ours to look at
        }
        try
        {
            var buffer = new char[1024];
            var size = (uint)buffer.Length;
            if (!QueryFullProcessImageName(process, 0, buffer, ref size))
            {
                return false;
            }
            var path = new string(buffer, 0, (int)size);
            return string.Equals(Path.GetFileName(path), ServiceFileName, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(IntPtr process, uint flags, [Out] char[] name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
