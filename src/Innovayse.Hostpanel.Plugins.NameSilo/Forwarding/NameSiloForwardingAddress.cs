using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Forwarding;

/// <summary>Validates the two sides of an e-mail forward before they reach a request address.</summary>
internal static partial class NameSiloForwardingAddress
{
    /// <summary>The catch-all local part the API accepts.</summary>
    private const string CatchAll = "*";

    /// <summary>The longest e-mail address the plugin passes on.</summary>
    private const int MaxAddressLength = 254;

    /// <summary>
    /// Reads the local part of a forward's source: either the local part alone, <c>*</c> for catch-all, or a full address
    /// on the same domain.
    /// </summary>
    /// <param name="source">The source as the host passed it.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <returns>The lower case local part, or <see langword="null"/> when it is not acceptable.</returns>
    public static string? LocalPart(string? source, string domain)
    {
        var text = source?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var at = text.LastIndexOf('@');
        if (at >= 0)
        {
            if (!string.Equals(text[(at + 1)..], domain, StringComparison.Ordinal))
            {
                return null;
            }

            text = text[..at];
        }

        return text == CatchAll || Local().IsMatch(text) ? text : null;
    }

    /// <summary>Validates a destination address.</summary>
    /// <param name="destination">The address.</param>
    /// <returns>The address, or <see langword="null"/> when it is not a plain address.</returns>
    public static string? Destination(string? destination)
    {
        var text = destination?.Trim();
        if (string.IsNullOrEmpty(text)
            || text.Length > MaxAddressLength
            || !MailAddress.TryCreate(text, out var parsed)
            || !string.Equals(parsed.Address, text, StringComparison.Ordinal))
        {
            return null;
        }

        return text;
    }

    /// <summary>A local part: 1 to 64 letters, digits, dots, hyphens, underscores or plus signs.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[a-z0-9._+-]{1,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Local();
}
