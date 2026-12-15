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

    public static bool IsGenuineService(NamedPipeClientStream pipe) =>
        GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid)
        && NativeProcess.ImagePath(pid) is { } path
        && string.Equals(Path.GetFileName(path), ServiceFileName, StringComparison.OrdinalIgnoreCase);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);
}
