using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Nirapotta.Core.Autoruns;

namespace Nirapotta.Service;

/// <summary>What we learn about one program file.</summary>
internal sealed record FileFacts(SignatureStatus Signature, string? Signer, string? Sha256);

/// <summary>
/// SHA-256 and Authenticode check of program files, with WinVerifyTrust (the same check
/// Windows does before running a downloaded program). Revocation is not checked online:
/// the service does not contact certificate servers. Only signatures embedded in the file
/// are checked; files signed through a Windows catalog (most of C:\Windows) would read as
/// unsigned, so files under the Windows folder are skipped (they are also admin-only).
/// Results are cached by path, size and last-write time.
/// </summary>
internal static partial class FileVerifier
{
    /// <summary>Bigger files are not hashed (time); their signature is still checked.</summary>
    public const long MaxHashBytes = 256L * 1024 * 1024;

    private static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), FileFacts> Cache = new();

    public static bool IsUnderWindows(string path) =>
        WindowsDir.Length > 1 && path.StartsWith(WindowsDir, StringComparison.OrdinalIgnoreCase);

    /// <summary>Null when the file is under Windows, missing or unreadable.</summary>
    public static FileFacts? Inspect(string path)
    {
        if (IsUnderWindows(path))
        {
            return null;
        }
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }
            var key = (info.FullName.ToUpperInvariant(), info.Length, info.LastWriteTimeUtc);
            if (Cache.TryGetValue(key, out var cached))
            {
                return cached;
            }
            var signature = Verify(info.FullName);
            var facts = new FileFacts(signature, signature is SignatureStatus.NotSigned or SignatureStatus.Unknown ? null : Signer(info.FullName), Hash(info));
            if (Cache.Count > 4096)
            {
                Cache.Clear();
            }
            Cache[key] = facts;
            return facts;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? Hash(FileInfo info)
    {
        if (info.Length > MaxHashBytes)
        {
            return null;
        }
        using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>Common name of the signing certificate (e.g. "Google LLC").</summary>
    private static string? Signer(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057 // Reads the Authenticode signer; X509CertificateLoader has no equivalent for signed files.
            using var cert = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return CommonName(cert.Subject);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    internal static string? CommonName(string subject)
    {
        foreach (var part in subject.Split(','))
        {
            var p = part.Trim();
            if (p.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                return p[3..].Trim('"');
            }
        }
        return subject.Length > 0 ? subject : null;
    }

    // --- WinVerifyTrust ------------------------------------------------------------------

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint WtdUiNone = 2;
    private const uint WtdRevokeNone = 0;
    private const uint WtdChoiceFile = 1;
    private const uint WtdStateActionVerify = 1;
    private const uint WtdStateActionClose = 2;
    private const uint WtdRevocationCheckNone = 0x10;
    private const uint WtdCacheOnlyUrlRetrieval = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct WintrustFileInfo
    {
        public uint CbStruct;
        public char* FilePath;
        public IntPtr File;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct WintrustData
    {
        public uint CbStruct;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public WintrustFileInfo* File;
        public uint StateAction;
        public IntPtr StateData;
        public char* UrlReference;
        public uint ProvFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [LibraryImport("wintrust.dll")]
    private static unsafe partial int WinVerifyTrust(IntPtr hwnd, Guid* action, WintrustData* data);

    private static unsafe SignatureStatus Verify(string path)
    {
        fixed (char* p = path)
        {
            var file = new WintrustFileInfo { CbStruct = (uint)sizeof(WintrustFileInfo), FilePath = p };
            var data = new WintrustData
            {
                CbStruct = (uint)sizeof(WintrustData),
                UiChoice = WtdUiNone,
                RevocationChecks = WtdRevokeNone,
                UnionChoice = WtdChoiceFile,
                File = &file,
                StateAction = WtdStateActionVerify,
                ProvFlags = WtdRevocationCheckNone | WtdCacheOnlyUrlRetrieval,
            };
            var action = GenericVerifyV2;
            var result = WinVerifyTrust(new IntPtr(-1), &action, &data);
            data.StateAction = WtdStateActionClose;
            _ = WinVerifyTrust(new IntPtr(-1), &action, &data);
            return Classify(unchecked((uint)result));
        }
    }

    /// <summary>Maps WinVerifyTrust results (winerror.h) to what the rules care about.</summary>
    internal static SignatureStatus Classify(uint result) => result switch
    {
        0 => SignatureStatus.Valid,
        0x800B0101 => SignatureStatus.Valid,          // CERT_E_EXPIRED: signed by a then-valid certificate, no timestamp
        0x800B0100 => SignatureStatus.NotSigned,      // TRUST_E_NOSIGNATURE
        0x800B0003 => SignatureStatus.NotSigned,      // TRUST_E_SUBJECT_FORM_UNKNOWN (not a signable file type)
        0x80096010 => SignatureStatus.Invalid,        // TRUST_E_BAD_DIGEST: file changed after signing
        0x80096004 => SignatureStatus.Invalid,        // TRUST_E_CERT_SIGNATURE
        0x800B0111 => SignatureStatus.Invalid,        // TRUST_E_EXPLICIT_DISTRUST: certificate blocked by Windows
        0x800B010C => SignatureStatus.Invalid,        // CERT_E_REVOKED
        0x800B0109 => SignatureStatus.Untrusted,      // CERT_E_UNTRUSTEDROOT (e.g. self-signed)
        0x800B010A => SignatureStatus.Untrusted,      // CERT_E_CHAINING
        _ => SignatureStatus.Unknown,                 // e.g. CRYPT_E_SECURITY_SETTINGS (admin policy), file locked
    };
}
