using System.Globalization;
using System.Text.RegularExpressions;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Domains;

/// <summary>Validates and normalizes domain and host names before they reach a request address.</summary>
internal static partial class NameSiloDomainName
{
    /// <summary>The longest domain name DNS allows.</summary>
    private const int MaxNameLength = 253;

    /// <summary>Converts unicode names to their ASCII (punycode) form.</summary>
    private static readonly IdnMapping Idn = new();

    /// <summary>Normalizes a registrable domain name: ASCII, lower case, at least two labels, no trailing dot.</summary>
    /// <param name="name">The name as the host passed it.</param>
    /// <returns>The normalized name, or <see langword="null"/> when it is not a valid domain name.</returns>
    public static string? Normalize(string? name)
    {
        var ascii = ToAscii(name);

        return ascii is not null && ascii.Contains('.', StringComparison.Ordinal) ? ascii : null;
    }

    /// <summary>Normalizes a host name such as a nameserver or a record target.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The normalized name, or <see langword="null"/> when it is not a valid host name.</returns>
    public static string? NormalizeHost(string? name)
    {
        return Normalize(name);
    }

    /// <summary>Converts a name to lower case ASCII and checks every label.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The ASCII name, or <see langword="null"/>.</returns>
    private static string? ToAscii(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string ascii;
        try
        {
            ascii = Idn.GetAscii(name.Trim().TrimEnd('.')).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (ascii.Length > MaxNameLength)
        {
            return null;
        }

        foreach (var label in ascii.Split('.'))
        {
            if (!Label().IsMatch(label))
            {
                return null;
            }
        }

        return ascii;
    }

    /// <summary>One DNS label: 1 to 63 letters, digits or inner hyphens.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Label();
}
