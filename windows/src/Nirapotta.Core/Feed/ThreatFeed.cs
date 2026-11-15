using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Nirapotta.Core.Feed;

/// <summary>
/// The signed threat feed (MalwareBazaar SHA-256 hashes, URLhaus domains), built daily by
/// .github/workflows/feed.yml with tools/feed.py and published as a GitHub release asset.
/// The app trusts it only when <see cref="FeedVerifier"/> accepts it: ECDSA P-256 signature
/// by the pinned key, a version newer than the last one accepted, and not expired.
/// </summary>
public sealed record ThreatFeed(long Version, DateTimeOffset Generated, DateTimeOffset Expires, IReadOnlySet<string> Sha256, IReadOnlySet<string> Domains)
{
    public bool IsExpired(DateTimeOffset now) => now >= Expires;
}

public enum FeedRejection
{
    None,
    NoKey,
    TooLarge,
    BadSignature,
    Malformed,
    Rollback,
    Expired,
}

public sealed record FeedCheck(ThreatFeed? Feed, FeedRejection Rejection)
{
    public bool Accepted => Feed is not null;
}

public static partial class FeedVerifier
{
    /// <summary>tools/feed.py caps the feed at 20 000 hashes and 20 000 domains, about 2 MB.</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    /// <summary>The pinned public key (data/feed-public-key.txt, base64 SubjectPublicKeyInfo). Empty: the feed is off.</summary>
    public static string PinnedKey { get; } = LoadPinnedKey();

    private static string LoadPinnedKey()
    {
        using var stream = typeof(FeedVerifier).Assembly.GetManifestResourceStream("Nirapotta.Feed.public-key.txt");
        if (stream is null)
        {
            return "";
        }
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Trim();
    }

    /// <param name="signature">Contents of feed.json.sig: base64 of a DER ECDSA signature over the exact bytes of feed.json.</param>
    /// <param name="lastVersion">Version of the last feed accepted (0 if none). An older feed is refused, so a captured old feed cannot be replayed.</param>
    /// <param name="allowExpired">For the copy saved on disk: old hashes are still bad hashes, so an expired feed is kept until a newer one arrives.</param>
    public static FeedCheck Verify(byte[] json, string signature, string publicKey, long lastVersion, DateTimeOffset now, bool allowExpired = false)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (string.IsNullOrWhiteSpace(publicKey))
        {
            return new(null, FeedRejection.NoKey);
        }
        if (json.Length > MaxBytes)
        {
            return new(null, FeedRejection.TooLarge);
        }
        if (!SignatureValid(json, signature, publicKey))
        {
            return new(null, FeedRejection.BadSignature);
        }
        // Parsed only after the signature checks out.
        var feed = Parse(json);
        if (feed is null)
        {
            return new(null, FeedRejection.Malformed);
        }
        if (feed.Version < lastVersion)
        {
            return new(null, FeedRejection.Rollback);
        }
        return feed.IsExpired(now) && !allowExpired ? new(null, FeedRejection.Expired) : new(feed, FeedRejection.None);
    }

    private static bool SignatureValid(byte[] json, string signature, string publicKey)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey.Trim()), out _);
            if (key.KeySize != 256)
            {
                return false;
            }
            return key.VerifyData(json, Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    internal static ThreatFeed? Parse(byte[] json)
    {
        FeedJson? raw;
        try
        {
            raw = JsonSerializer.Deserialize<FeedJson>(json);
        }
        catch (JsonException)
        {
            return null;
        }
        if (raw is null || raw.Format != 1 || raw.Version <= 0 || raw.Expires <= raw.Generated)
        {
            return null;
        }
        var hashes = raw.Sha256 ?? [];
        var domains = raw.Domains ?? [];
        if (!hashes.All(h => Sha256Pattern().IsMatch(h)) || !domains.All(d => DomainPattern().IsMatch(d)))
        {
            return null;
        }
        return new ThreatFeed(raw.Version, raw.Generated, raw.Expires,
            hashes.ToHashSet(StringComparer.Ordinal), domains.ToHashSet(StringComparer.Ordinal));
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex("^(?=.{1,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\\.)+[a-z][a-z0-9-]{0,62}$")]
    private static partial Regex DomainPattern();

    private sealed record FeedJson(
        [property: JsonPropertyName("format")] int Format,
        [property: JsonPropertyName("version")] long Version,
        [property: JsonPropertyName("generated")] DateTimeOffset Generated,
        [property: JsonPropertyName("expires")] DateTimeOffset Expires,
        [property: JsonPropertyName("sha256")] List<string>? Sha256,
        [property: JsonPropertyName("domains")] List<string>? Domains);
}
