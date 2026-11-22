using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nirapotta.Core.Links;

/// <summary>What the checker concludes. It never says "safe": only that it found no known warning sign.</summary>
public enum LinkVerdict
{
    NotALink,
    NoKnownSigns,
    Caution,
    Danger,
}

/// <summary>High makes the verdict Danger, Medium Caution; Low is a note (e.g. "this is bKash's known site").</summary>
public enum LinkSeverity
{
    Low,
    Medium,
    High,
}

/// <param name="Code">Stable id, also the string-table key (Link_{Code}); shared with Android and the test cases.</param>
public sealed record LinkFinding(string Code, LinkSeverity Severity, IReadOnlyDictionary<string, string> Facts);

/// <param name="Url">The link as understood (scheme added when the text had none).</param>
/// <param name="Host">ASCII host (punycode for international names).</param>
/// <param name="Domain">The registrable part of the host, e.g. bkash.com for www.bkash.com.</param>
/// <param name="FeedChecked">False when no threat list was available, so the UI can say so.</param>
/// <param name="StaleFeedMade">When the list that was used is past its expiry date (it could not be updated): the
/// day it was made, so the UI can say the list is old. Null while the list is current.</param>
public sealed record LinkReport(LinkVerdict Verdict, string? Url, string? Host, string? Domain, IReadOnlyList<LinkFinding> Findings, bool FeedChecked, DateTimeOffset? StaleFeedMade = null)
{
    public static LinkReport NotALink { get; } = new(LinkVerdict.NotALink, null, null, null, [], false);

    /// <summary>Notes the list's date when it was used although out of date (see <see cref="StaleFeedMade"/>).</summary>
    public LinkReport WithFeedAge(Feed.ThreatFeed? feed, DateTimeOffset now) =>
        FeedChecked && feed is not null && feed.IsExpired(now) ? this with { StaleFeedMade = feed.Generated } : this;
}

public sealed record LinkBrand(string Id, string Name, IReadOnlyList<string> Tokens, IReadOnlyList<string> Official);

/// <summary>data/links/link-rules.json.</summary>
public sealed record LinkRules(IReadOnlyList<LinkBrand> Brands, IReadOnlyList<string> Shorteners, IReadOnlyList<string> ScholarshipWords)
{
    public static LinkRules LoadEmbedded()
    {
        using var stream = typeof(LinkRules).Assembly.GetManifestResourceStream("Nirapotta.Links.link-rules.json")
            ?? throw new InvalidOperationException("Embedded link-rules.json is missing.");
        return Parse(stream);
    }

    public static LinkRules Parse(Stream json) =>
        JsonSerializer.Deserialize(json, LinkJson.Default.LinkRules) ?? throw new InvalidDataException("Empty link rules.");
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LinkRules))]
internal sealed partial class LinkJson : JsonSerializerContext;

/// <summary>
/// Looks at a pasted link without opening it: threat list, look-alike names of bKash and others,
/// hidden destinations (user@host, shorteners), app downloads, international look-alike letters.
/// Pure and offline, so Android and Windows give the same answer for data/links/link-cases.json.
/// </summary>
public sealed class LinkChecker(LinkRules rules, Func<string, bool>? isFeedDomain = null)
{
    /// <summary>Longer text is not looked at (the pipe and the UI limit it too).</summary>
    public const int MaxInput = 2048;

    /// <summary>Every finding code; the apps have a title and a text for each (Link_{code}).</summary>
    public static IReadOnlyList<string> Codes { get; } =
    [
        "feed-listed", "brand-impersonation", "brand-typo", "brand-unconfirmed", "userinfo-trick", "app-download",
        "app-download-official", "shortener", "ip-address", "international-letters", "scholarship-not-gov", "no-https", "official-site",
    ];

    // .bd second levels that are registries' own suffixes (anyone can register under com/net/org,
    // institutions under edu/ac, government only under gov/mil). Not the full Public Suffix List.
    private static readonly HashSet<string> BdSecondLevel = new(StringComparer.Ordinal) { "com", "net", "org", "edu", "ac", "gov", "mil", "info" };

    private static readonly HashSet<string> TwoPartSuffixes = new(StringComparer.Ordinal)
    {
        "co.uk", "org.uk", "ac.uk", "gov.uk", "com.au", "net.au", "org.au", "co.in", "net.in", "org.in", "gov.in", "ac.in",
        "co.jp", "com.br", "com.cn", "com.my", "com.pk", "com.np", "co.id", "com.sg", "com.tr",
    };

    private static readonly string[] AppFileEndings = [".apk", ".xapk", ".apks"];

    private readonly HashSet<string> _shorteners = new(rules.Shorteners, StringComparer.Ordinal);

    public LinkReport Check(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxInput)
        {
            return LinkReport.NotALink;
        }
        if (FindCandidate(text) is not { } candidate || !Uri.TryCreate(candidate.Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return LinkReport.NotALink;
        }

        var findings = new List<LinkFinding>();
        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            // https://bkash.com@evil.example/ opens evil.example; the part before @ is decoration.
            findings.Add(Finding("userinfo-trick", LinkSeverity.High, ("shown", Uri.UnescapeDataString(uri.UserInfo)), ("host", host)));
        }
        if (candidate.TypedHttp)
        {
            findings.Add(Finding("no-https", LinkSeverity.Low));
        }

        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6)
        {
            findings.Add(Finding("ip-address", LinkSeverity.Medium, ("host", host)));
            CheckPath(uri, null, findings);
            return Report(uri, host, null, findings);
        }

        var labels = host.Split('.');
        var domain = Registrable(labels);

        if (isFeedDomain is not null && SelfAndParents(labels, domain).FirstOrDefault(isFeedDomain) is { } listed)
        {
            findings.Add(Finding("feed-listed", LinkSeverity.High, ("domain", listed)));
        }

        var official = rules.Brands.FirstOrDefault(b => b.Official.Contains(domain, StringComparer.Ordinal));
        if (official is not null)
        {
            findings.Add(Finding("official-site", LinkSeverity.Low, ("brand", official.Name), ("domain", domain)));
        }

        var unicodeHost = ToUnicode(host);
        if (labels.Any(l => l.StartsWith("xn--", StringComparison.Ordinal)))
        {
            findings.Add(Finding("international-letters", LinkSeverity.Medium, ("shown", unicodeHost), ("host", host)));
        }

        CheckBrands(unicodeHost, domain, official, findings);

        if (_shorteners.Contains(domain))
        {
            findings.Add(Finding("shortener", LinkSeverity.Medium, ("domain", domain)));
        }

        if (!domain.EndsWith(".gov.bd", StringComparison.Ordinal) && !domain.EndsWith(".edu.bd", StringComparison.Ordinal)
            && rules.ScholarshipWords.FirstOrDefault(w => Fold(unicodeHost).Contains(w, StringComparison.Ordinal)) is { } word)
        {
            findings.Add(Finding("scholarship-not-gov", LinkSeverity.Medium, ("word", word), ("domain", domain)));
        }

        CheckPath(uri, official, findings);
        return Report(uri, host, domain, findings);
    }

    private LinkReport Report(Uri uri, string host, string? domain, List<LinkFinding> findings)
    {
        var verdict = findings.Any(f => f.Severity == LinkSeverity.High) ? LinkVerdict.Danger
            : findings.Any(f => f.Severity == LinkSeverity.Medium) ? LinkVerdict.Caution
            : LinkVerdict.NoKnownSigns;
        var ordered = findings.OrderByDescending(f => f.Severity).ThenBy(f => f.Code, StringComparer.Ordinal).ToList();
        return new LinkReport(verdict, uri.AbsoluteUri, host, domain, ordered, isFeedDomain is not null);
    }

    private void CheckBrands(string unicodeHost, string domain, LinkBrand? official, List<LinkFinding> findings)
    {
        // Everything left of the public suffix, folded: "www.bkash-bonus.example" -> "wwwbkashbonus".
        var labels = unicodeHost.Split('.');
        var suffixLabels = domain.Count(c => c == '.');
        var folded = Fold(string.Concat(labels[..^suffixLabels]));
        var registrableLabel = Fold(labels[^(suffixLabels + 1)]);

        foreach (var brand in rules.Brands)
        {
            if (ReferenceEquals(brand, official))
            {
                continue;
            }
            var mentioned = brand.Tokens.FirstOrDefault(t => folded.Contains(t, StringComparison.Ordinal));
            var typo = mentioned is null ? brand.Tokens.FirstOrDefault(t => t.Length >= 4 && IsTypoOf(registrableLabel, t)) : null;
            if (mentioned is null && typo is null)
            {
                continue;
            }
            var code = (mentioned is not null, brand.Official.Count > 0) switch
            {
                (true, true) => "brand-impersonation",
                (false, true) => "brand-typo",
                _ => "brand-unconfirmed",
            };
            var severity = brand.Official.Count > 0 ? LinkSeverity.High : LinkSeverity.Medium;
            findings.Add(brand.Official.Count > 0
                ? Finding(code, severity, ("brand", brand.Name), ("official", brand.Official[0]), ("domain", domain))
                : Finding(code, severity, ("brand", brand.Name), ("domain", domain)));
        }
    }

    private static void CheckPath(Uri uri, LinkBrand? official, List<LinkFinding> findings)
    {
        var path = Uri.UnescapeDataString(uri.AbsolutePath).ToLowerInvariant();
        if (AppFileEndings.Any(e => path.EndsWith(e, StringComparison.Ordinal)))
        {
            // Fake bKash and "scholarship" apps (SikkahBot) spread as APK links; even a real
            // company's app is safer from Play Store, so this is only a caution on its own site.
            findings.Add(official is null
                ? Finding("app-download", LinkSeverity.High)
                : Finding("app-download-official", LinkSeverity.Medium, ("brand", official.Name)));
        }
    }

    private static LinkFinding Finding(string code, LinkSeverity severity, params (string Key, string Value)[] facts) =>
        new(code, severity, facts.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal));

    private sealed record Candidate(string Url, bool TypedHttp);

    /// <summary>The first word that is a web address; text around it (an SMS) is ignored.</summary>
    private static Candidate? FindCandidate(string text)
    {
        foreach (var raw in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw.Trim('(', ')', '[', ']', '{', '}', '<', '>', '"', '\'', '`', ',', ';', '!', '?', '।').TrimEnd('.', ':');
            if (word.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return new Candidate(word, TypedHttp: true);
            }
            if (word.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return new Candidate(word, TypedHttp: false);
            }
            if (word.Contains("://", StringComparison.Ordinal))
            {
                continue;
            }
            var hostPart = word.Split('/', '?', '#')[0];
            // someone@example.com is an e-mail address, not a link (with a path it is the @ trick).
            if (hostPart.Contains('@', StringComparison.Ordinal) && hostPart.Length == word.Length)
            {
                continue;
            }
            var bareHost = hostPart[(hostPart.LastIndexOf('@') + 1)..].Split(':')[0];
            if (LooksLikeHost(bareHost))
            {
                return new Candidate("http://" + word, TypedHttp: false);
            }
        }
        return null;
    }

    private static bool LooksLikeHost(string host)
    {
        var labels = host.Split('.');
        if (labels.Length < 2 || labels.Any(l => l.Length == 0 || l.Length > 63))
        {
            return false;
        }
        if (labels.Length == 4 && labels.All(l => byte.TryParse(l, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return true;
        }
        var tld = labels[^1];
        return (tld.Length >= 2 && tld.All(char.IsLetter)) || tld.StartsWith("xn--", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>bkash.com for www.bkash.com; nagad.com.bd for www.nagad.com.bd.</summary>
    internal static string Registrable(string[] labels)
    {
        if (labels.Length >= 3 && ((labels[^1] == "bd" && BdSecondLevel.Contains(labels[^2])) || TwoPartSuffixes.Contains(labels[^2] + "." + labels[^1])))
        {
            return string.Join('.', labels[^3..]);
        }
        return labels.Length >= 2 ? string.Join('.', labels[^2..]) : labels[0];
    }

    /// <summary>a.b.example.com, b.example.com, example.com.</summary>
    private static IEnumerable<string> SelfAndParents(string[] labels, string domain)
    {
        var count = domain.Count(c => c == '.') + 1;
        for (var i = 0; labels.Length - i >= count; i++)
        {
            yield return string.Join('.', labels[i..]);
        }
    }

    private static string ToUnicode(string host)
    {
        try
        {
            return new IdnMapping().GetUnicode(host).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return host;
        }
    }

    // Letters from other alphabets that look like Latin ones, and digits used as letters.
    private static readonly Dictionary<char, char> LookAlike = new()
    {
        ['а'] = 'a', ['е'] = 'e', ['о'] = 'o', ['р'] = 'p', ['с'] = 'c', ['у'] = 'y', ['х'] = 'x', ['і'] = 'i', ['ј'] = 'j',
        ['һ'] = 'h', ['ԁ'] = 'd', ['ӏ'] = 'l', ['к'] = 'k', ['ѕ'] = 's', ['ԛ'] = 'q', ['ԝ'] = 'w', ['ս'] = 'u', ['ո'] = 'n',
        ['ο'] = 'o', ['α'] = 'a', ['ν'] = 'v', ['κ'] = 'k', ['ρ'] = 'p', ['ι'] = 'i', ['ɡ'] = 'g', ['ı'] = 'i', ['ł'] = 'l',
        ['0'] = 'o', ['1'] = 'l', ['3'] = 'e', ['4'] = 'a', ['5'] = 's', ['7'] = 't',
    };

    /// <summary>Folds look-alikes so "b-ka5h", "bkаsh" (Cyrillic а) and "nagacl" read as bkash and nagad.</summary>
    internal static string Fold(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
        {
            if (c is '-' or '_')
            {
                continue;
            }
            sb.Append(LookAlike.TryGetValue(c, out var latin) ? latin : c);
        }
        return sb.Replace("rn", "m").Replace("vv", "w").Replace("cl", "d").ToString();
    }

    /// <summary>
    /// One swapped pair (bksah) or one extra letter (bkassh, nagadd). Not a missing or changed
    /// letter: too many honest words are one letter from a brand ("bash", "nagar").
    /// </summary>
    internal static bool IsTypoOf(string s, string token)
    {
        if (s == token)
        {
            return false;
        }
        if (s.Length == token.Length)
        {
            var i = 0;
            while (s[i] == token[i])
            {
                i++;
            }
            return i < s.Length - 1 && s[i] == token[i + 1] && s[i + 1] == token[i] && string.Equals(s[(i + 2)..], token[(i + 2)..], StringComparison.Ordinal);
        }
        if (s.Length == token.Length + 1)
        {
            for (var i = 0; i < s.Length; i++)
            {
                if (string.Equals(s.Remove(i, 1), token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        return false;
    }
}
