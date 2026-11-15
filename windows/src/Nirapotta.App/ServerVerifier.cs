using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Nirapotta.App;

/// <summary>
/// Checks that the process holding the pipe is the Nirapotta service before the
/// UI trusts anything it says (threat model S3). Day 2 compares the process name;
/// once releases are signed (Day 27) this also verifies the executable's signer.
/// </summary>
internal static partial class ServerVerifier
{
    private const string ServiceProcessName = "Nirapotta.Service";

    public static bool IsGenuineService(NamedPipeClientStream pipe)
    {
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid))
        {
            return false;
        }
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return string.Equals(process.ProcessName, ServiceProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false; // process already exited
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);
}
