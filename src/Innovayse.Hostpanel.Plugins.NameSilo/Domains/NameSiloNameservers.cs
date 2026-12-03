using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Domains;

/// <summary>The nameserver list rules of the NameSilo API: 2 to 13 host names, passed as <c>ns1</c>..<c>ns13</c>.</summary>
internal static class NameSiloNameservers
{
    /// <summary>The fewest nameservers the API takes.</summary>
    private const int MinCount = 2;

    /// <summary>The most nameservers the API takes.</summary>
    private const int MaxCount = 13;

    /// <summary>Validates and normalizes a list of nameservers.</summary>
    /// <param name="nameservers">The list as the host passed it.</param>
    /// <returns>The lower case, distinct names in order, or <see langword="null"/> when the list is not acceptable.</returns>
    public static IReadOnlyList<string>? Normalize(IReadOnlyList<string> nameservers)
    {
        ArgumentNullException.ThrowIfNull(nameservers);

        List<string> names = [];
        foreach (var nameserver in nameservers)
        {
            var name = NameSiloDomainName.NormalizeHost(nameserver);
            if (name is null)
            {
                return null;
            }

            if (!names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }

        return names.Count is >= MinCount and <= MaxCount ? names : null;
    }

    /// <summary>Tells whether two normalized lists name the same servers, in any order.</summary>
    /// <param name="left">One list.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true"/> when they hold the same names.</returns>
    public static bool SameSet(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        return left.Count == right.Count && left.ToHashSet(StringComparer.Ordinal).SetEquals(right);
    }

    /// <summary>Builds the <c>ns1</c>..<c>nsN</c> parameters.</summary>
    /// <param name="nameservers">The normalized list.</param>
    /// <returns>The parameters.</returns>
    public static IEnumerable<KeyValuePair<string, string>> ToParameters(IReadOnlyList<string> nameservers)
    {
        return nameservers.Select((name, index) =>
            new KeyValuePair<string, string>("ns" + (index + 1).ToString(CultureInfo.InvariantCulture), name));
    }
}
