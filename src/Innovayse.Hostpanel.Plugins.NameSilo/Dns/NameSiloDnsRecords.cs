using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Domains;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Dns;

/// <summary>
/// Maps DNS records between the host and NameSilo. <c>dnsListRecords</c> documents the types A, AAAA, CNAME, MX and TXT
/// and returns the host as a full name; <c>dnsAddRecord</c> takes the host without the domain. SRV and CAA use a
/// <c>X:Y:Z</c> value that <c>dnsListRecords</c> does not document, so the plugin does not manage them.
/// </summary>
internal static partial class NameSiloDnsRecords
{
    /// <summary>The host of a record at the zone apex, as the host passes it.</summary>
    public const string Apex = "@";

    /// <summary>The longest text a TXT record may carry through the API.</summary>
    private const int MaxTextLength = 2048;

    /// <summary>The largest MX priority.</summary>
    private const int MaxPriority = ushort.MaxValue;

    /// <summary>The record types the plugin manages, by the API's name.</summary>
    private static readonly IReadOnlyDictionary<RegistrarDnsRecordType, string> TypeNames = new Dictionary<RegistrarDnsRecordType, string>
    {
        [RegistrarDnsRecordType.A] = "A",
        [RegistrarDnsRecordType.Aaaa] = "AAAA",
        [RegistrarDnsRecordType.Cname] = "CNAME",
        [RegistrarDnsRecordType.Mx] = "MX",
        [RegistrarDnsRecordType.Txt] = "TXT",
    };

    /// <summary>Tells whether the plugin manages records of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> for A, AAAA, CNAME, MX and TXT.</returns>
    public static bool IsManaged(RegistrarDnsRecordType type)
    {
        return TypeNames.ContainsKey(type);
    }

    /// <summary>Answers the API's name of a managed type.</summary>
    /// <param name="type">A managed type.</param>
    /// <returns>The name.</returns>
    public static string TypeName(RegistrarDnsRecordType type)
    {
        return TypeNames[type];
    }

    /// <summary>Validates a record and normalizes its host and value.</summary>
    /// <param name="record">The record as the host passed it.</param>
    /// <returns>The normalized record, or <see langword="null"/> when it does not fit its type.</returns>
    public static RegistrarDnsRecord? Normalize(RegistrarDnsRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var host = NormalizeRelativeHost(record.Host);
        if (host is null || !IsManaged(record.Type) || record.Ttl < 1)
        {
            return null;
        }

        var value = NormalizeValue(record.Type, record.Value);
        if (value is null)
        {
            return null;
        }

        int? priority = null;
        if (record.Type == RegistrarDnsRecordType.Mx)
        {
            if (record.Priority is not { } mx || mx is < 0 or > MaxPriority)
            {
                return null;
            }

            priority = mx;
        }

        return record with { Host = host, Value = value, Priority = priority };
    }

    /// <summary>Reads one <c>resource_record</c> entry, relative to the domain.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <returns>The record, or <see langword="null"/> for a type the plugin does not manage or a malformed entry.</returns>
    public static RegistrarDnsRecord? FromEntry(JsonElement entry, string domain)
    {
        var typeName = NameSiloJson.Text(entry, "type");
        var type = TypeNames.FirstOrDefault(pair => string.Equals(pair.Value, typeName, StringComparison.OrdinalIgnoreCase)).Key;
        var id = NameSiloJson.Text(entry, "record_id");
        var host = NameSiloJson.Text(entry, "host");
        var value = NameSiloJson.Text(entry, "value");
        var ttl = NameSiloJson.Integer(entry, "ttl");
        if (!IsManaged(type) || id is null || host is null || value is null || ttl is null)
        {
            return null;
        }

        int? priority = type == RegistrarDnsRecordType.Mx ? NameSiloJson.Integer(entry, "distance") : null;
        var record = new RegistrarDnsRecord(id, type, ToRelativeHost(host, domain), value, ttl.Value, priority);

        return Normalize(record) is { } normalized ? normalized with { Id = id } : null;
    }

    /// <summary>Tells whether two normalized records hold the same content, ignoring their ids.</summary>
    /// <param name="left">One record.</param>
    /// <param name="right">The other.</param>
    /// <param name="compareTtl">Whether the TTL must match too.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public static bool SameContent(RegistrarDnsRecord left, RegistrarDnsRecord right, bool compareTtl)
    {
        return left.Type == right.Type
            && string.Equals(left.Host, right.Host, StringComparison.Ordinal)
            && string.Equals(left.Value, right.Value, left.Type == RegistrarDnsRecordType.Txt ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)
            && left.Priority == right.Priority
            && (!compareTtl || left.Ttl == right.Ttl);
    }

    /// <summary>Builds the <c>rrhost</c> parameter: the host without the domain, empty for the apex.</summary>
    /// <param name="record">A normalized record.</param>
    /// <returns>The value.</returns>
    public static string ApiHost(RegistrarDnsRecord record)
    {
        return record.Host == Apex ? string.Empty : record.Host;
    }

    /// <summary>Builds the content parameters shared by add and update.</summary>
    /// <param name="record">A normalized record.</param>
    /// <returns>The <c>rrhost</c>, <c>rrvalue</c>, <c>rrttl</c> and, for MX, <c>rrdistance</c> parameters.</returns>
    public static IEnumerable<KeyValuePair<string, string>> ContentParameters(RegistrarDnsRecord record)
    {
        yield return new("rrhost", ApiHost(record));
        yield return new("rrvalue", record.Value);
        yield return new("rrttl", record.Ttl.ToString(CultureInfo.InvariantCulture));
        if (record.Priority is { } priority)
        {
            yield return new("rrdistance", priority.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Turns a full host name of a listed record into one relative to the domain.</summary>
    /// <param name="host">The listed host.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <returns>The relative host, or <see cref="Apex"/>.</returns>
    private static string ToRelativeHost(string host, string domain)
    {
        var name = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (name.Length == 0 || string.Equals(name, domain, StringComparison.Ordinal))
        {
            return Apex;
        }

        var suffix = "." + domain;
        return name.EndsWith(suffix, StringComparison.Ordinal) ? name[..^suffix.Length] : name;
    }

    /// <summary>Validates a relative host: <see cref="Apex"/>, or labels with an optional leading wildcard.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The lower case host, or <see langword="null"/>.</returns>
    private static string? NormalizeRelativeHost(string? host)
    {
        var name = host?.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(name) || name == Apex)
        {
            return Apex;
        }

        return RelativeHost().IsMatch(name) ? name : null;
    }

    /// <summary>
    /// A host relative to the zone: a wildcard, or dot separated labels of letters, digits, hyphens and underscores (for
    /// names such as <c>_dmarc</c>), optionally under a leading wildcard label.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^(?:\*|(?:\*\.)?[a-z0-9_](?:[a-z0-9_-]{0,61}[a-z0-9_])?(?:\.[a-z0-9_](?:[a-z0-9_-]{0,61}[a-z0-9_])?)*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex RelativeHost();

    /// <summary>Validates a value for its type.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="value">The value.</param>
    /// <returns>The normalized value, or <see langword="null"/>.</returns>
    private static string? NormalizeValue(RegistrarDnsRecordType type, string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return type switch
        {
            RegistrarDnsRecordType.A => IpAddress(trimmed, AddressFamily.InterNetwork),
            RegistrarDnsRecordType.Aaaa => IpAddress(trimmed, AddressFamily.InterNetworkV6),
            RegistrarDnsRecordType.Cname or RegistrarDnsRecordType.Mx => NameSiloDomainName.NormalizeHost(trimmed),
            RegistrarDnsRecordType.Txt => trimmed.Length <= MaxTextLength && !trimmed.Any(char.IsControl) ? trimmed : null,
            _ => null,
        };
    }

    /// <summary>Validates an IP address of one family.</summary>
    /// <param name="value">The text.</param>
    /// <param name="family">The family.</param>
    /// <returns>The canonical text, or <see langword="null"/>.</returns>
    private static string? IpAddress(string value, AddressFamily family)
    {
        return IPAddress.TryParse(value, out var address) && address.AddressFamily == family ? address.ToString() : null;
    }
}
