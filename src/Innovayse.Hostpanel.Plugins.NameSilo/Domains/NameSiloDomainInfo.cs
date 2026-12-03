using System.Text.Json;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Domains;

/// <summary>What <c>getDomainInfo</c> says about a domain of the account.</summary>
/// <param name="ExpiresAt">The expiry date, or <see langword="null"/> when the reply did not carry one.</param>
/// <param name="Locked">Whether the registrar lock is on, or <see langword="null"/>.</param>
/// <param name="Private">Whether WHOIS privacy is on, or <see langword="null"/>.</param>
/// <param name="AutoRenew">Whether the domain renews automatically, or <see langword="null"/>.</param>
/// <param name="Nameservers">The nameservers in position order, lower case.</param>
/// <param name="RegistrantContactId">The contact profile id of the registrant, or <see langword="null"/>.</param>
internal sealed record NameSiloDomainInfo(
    DateTimeOffset? ExpiresAt,
    bool? Locked,
    bool? Private,
    bool? AutoRenew,
    IReadOnlyList<string> Nameservers,
    string? RegistrantContactId)
{
    /// <summary>Reads the documented <c>getDomainInfo</c> reply.</summary>
    /// <param name="reply">The <c>reply</c> object.</param>
    /// <returns>The domain's state.</returns>
    public static NameSiloDomainInfo From(JsonElement reply)
    {
        var nameservers = NameSiloJson.Items(reply, "nameservers")
            .Select(item => (Position: NameSiloJson.Integer(item, "position") ?? int.MaxValue, Name: NameSiloJson.Text(item, "nameserver")))
            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
            .OrderBy(item => item.Position)
            .Select(item => (item.Name ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant())
            .ToList();

        string? registrant = null;
        if (reply.TryGetProperty("contact_ids", out var contacts))
        {
            registrant = NameSiloJson.Text(contacts, "registrant");
        }

        return new NameSiloDomainInfo(
            NameSiloJson.Date(reply, "expires"),
            NameSiloJson.Flag(reply, "locked"),
            NameSiloJson.Flag(reply, "private"),
            NameSiloJson.Flag(reply, "auto_renew"),
            nameservers,
            string.IsNullOrWhiteSpace(registrant) ? null : registrant);
    }
}
