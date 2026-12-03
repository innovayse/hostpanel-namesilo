using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Domains;

/// <summary>
/// Reads a domain of the account with <c>getDomainInfo</c>. The API documents only the success reply, so any other code
/// is read as "the account does not hold this domain": the plugin then never claims a domain it cannot read back.
/// A failure to reach the API propagates, because then nothing is known.
/// </summary>
internal sealed class NameSiloDomainLookup
{
    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Initializes a new instance of the <see cref="NameSiloDomainLookup"/> class.</summary>
    /// <param name="client">The API client.</param>
    public NameSiloDomainLookup(NameSiloClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        _client = client;
    }

    /// <summary>Reads a domain of the account.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The domain's state, or <see langword="null"/> when the account does not hold it.</returns>
    public async Task<NameSiloDomainInfo?> FindAsync(RegistrarConnection connection, string domain, CancellationToken ct)
    {
        var reply = await _client.SendAsync(connection, NameSiloOperations.GetDomainInfo, [new("domain", domain)], ct);

        return reply.IsSuccess ? NameSiloDomainInfo.From(reply.Body) : null;
    }
}
