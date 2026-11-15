using System.Security.AccessControl;
using System.Security.Principal;

namespace Nirapotta.Service;

/// <summary>
/// %ProgramData%\Nirapotta, readable and writable only by SYSTEM and
/// Administrators. Inherited permissions (ProgramData lets every user create
/// files) are removed, so a normal user cannot read or plant files here.
/// </summary>
internal static class DataDirectory
{
    public static string EnsureCreated()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nirapotta");
        var info = Directory.CreateDirectory(path);

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        }
        info.SetAccessControl(security);
        return path;
    }
}
