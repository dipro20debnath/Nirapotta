using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Service;

/// <summary>
/// Creates the service's pipe instances with a strict ACL (threat model S3, S4):
/// SYSTEM and Administrators get full control, users logged on at the machine
/// (INTERACTIVE) may read and write, and network logons are denied outright.
/// The first instance claims the name with FirstPipeInstance so a process that
/// created the pipe earlier makes the service fail loudly instead of sharing it.
/// </summary>
internal sealed class SecurePipeFactory
{
    private bool _first = true;

    public NamedPipeServerStream Create()
    {
        var options = PipeOptions.Asynchronous;
        if (_first)
        {
            options |= PipeOptions.FirstPipeInstance;
            _first = false;
        }
        return NamedPipeServerStreamAcl.Create(
            PipeProtocol.PipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances, // PipeHost counts the clients
            PipeTransmissionMode.Byte,
            options,
            inBufferSize: 0,
            outBufferSize: 0,
            BuildSecurity());
    }

    internal static PipeSecurity BuildSecurity()
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return security;
    }
}
