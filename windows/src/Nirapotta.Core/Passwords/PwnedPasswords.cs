using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nirapotta.Core.Passwords;

/// <summary>
/// Day 22: has this password appeared in a known data breach? Have I Been Pwned's Pwned Passwords
/// range API with k-anonymity: only the first 5 hex characters of the password's SHA-1 hash leave
/// the computer; the matching is done here. "Add-Padding" hides how many real matches the answer
/// has. The service still sees that prefix, the IP address and the time. Nothing is stored.
/// </summary>
public static class PwnedPasswords
{
    public const string RangeUrl = "https://api.pwnedpasswords.com/range/";

    /// <summary>SHA-1 of the UTF-8 password in upper-case hex, split into the 5-character prefix sent and the 35-character suffix kept.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "The Pwned Passwords API is keyed by SHA-1; it is a lookup key, not protection.")]
    public static (string Prefix, string Suffix) Split(string password)
    {
        var hex = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        return (hex[..5], hex[5..]);
    }

    /// <summary>How often the suffix appears in a range answer ("SUFFIX:COUNT" lines); padding lines have count 0.</summary>
    public static long CountIn(string response, string suffix)
    {
        foreach (var line in response.Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon != 35 || !string.Equals(line[..colon], suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            return long.TryParse(line[(colon + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        }
        return 0;
    }

    /// <returns>How many times the password was seen in breaches (0: not found), or null when the service could not be reached.</returns>
    public static async Task<long?> CheckAsync(HttpClient http, string password, CancellationToken ct)
    {
        var (prefix, suffix) = Split(password);
        using var request = new HttpRequestMessage(HttpMethod.Get, RangeUrl + prefix);
        request.Headers.TryAddWithoutValidation("Add-Padding", "true");
        request.Headers.UserAgent.ParseAdd("Nirapotta-password-check");
        try
        {
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }
            return CountIn(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false), suffix);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }
}
