using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Domains;

/// <summary>
/// The settings of a domain the account holds: nameservers, registrar lock, automatic renewal, WHOIS privacy, the outgoing
/// transfer, and the public WHOIS lookup. Each change reads the state first or relies on the documented "already" reply
/// codes, so a repeat answers <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
internal sealed class NameSiloDomainService
{
    /// <summary>The <c>registered</c> value of <c>whoisInfo</c> for a registered domain.</summary>
    private const string RegisteredValue = "yes";

    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Reads domains of the account.</summary>
    private readonly NameSiloDomainLookup _lookup;

    /// <summary>The plugin's log.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NameSiloDomainService"/> class.</summary>
    /// <param name="client">The API client.</param>
    /// <param name="lookup">Reads domains of the account.</param>
    /// <param name="logger">The plugin's log.</param>
    public NameSiloDomainService(NameSiloClient client, NameSiloDomainLookup lookup, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _lookup = lookup;
        _logger = logger;
    }

    /// <summary>Replaces the nameservers; the same set is a success.</summary>
    /// <param name="context">The domain and the nameservers.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> SetNameserversAsync(RegistrarNameserversContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var nameservers = NameSiloNameservers.Normalize(context.Nameservers);
        if (nameservers is null)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.NameserverInvalid);
        }

        var held = await _lookup.FindAsync(context.Connection, domain, ct);
        if (held is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        if (NameSiloNameservers.SameSet(held.Nameservers, nameservers))
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        List<KeyValuePair<string, string>> parameters = [new("domain", domain), .. NameSiloNameservers.ToParameters(nameservers)];
        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.ChangeNameServers, parameters, ct);
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        LogRefusal(NameSiloOperations.ChangeNameServers, reply.Code);
        return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.NameserverInvalid);
    }

    /// <summary>Turns the registrar lock on or off.</summary>
    /// <param name="context">The domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> SetRegistrarLockAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        return context.Enabled
            ? ToggleAsync(context, NameSiloOperations.DomainLock, NameSiloReplyCodes.AlreadyLocked, ct)
            : ToggleAsync(context, NameSiloOperations.DomainUnlock, NameSiloReplyCodes.AlreadyUnlocked, ct);
    }

    /// <summary>Turns automatic renewal on or off.</summary>
    /// <param name="context">The domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> SetAutoRenewAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        return context.Enabled
            ? ToggleAsync(context, NameSiloOperations.AddAutoRenewal, NameSiloReplyCodes.AutoRenewAlreadyOn, ct)
            : ToggleAsync(context, NameSiloOperations.RemoveAutoRenewal, NameSiloReplyCodes.AutoRenewAlreadyOff, ct);
    }

    /// <summary>Turns WHOIS privacy on or off; the documented operations have no "already" code, so the state is read first.</summary>
    /// <param name="context">The domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> SetWhoisPrivacyAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var held = await _lookup.FindAsync(context.Connection, domain, ct);
        if (held is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        if (held.Private == context.Enabled)
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        var operation = context.Enabled ? NameSiloOperations.AddPrivacy : NameSiloOperations.RemovePrivacy;
        var reply = await _client.SendAsync(context.Connection, operation, [new("domain", domain)], ct);
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        LogRefusal(operation, reply.Code);
        return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
    }

    /// <summary>
    /// Prepares an outgoing transfer: unlocks the domain and has NameSilo e-mail the authorization code to the
    /// administrative contact, the only way the API hands the code out.
    /// </summary>
    /// <param name="context">The domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> InitiateOutgoingTransferAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var unlocked = await ToggleAsync(
            new RegistrarFlagContext(context.Connection, context.Domain, false),
            NameSiloOperations.DomainUnlock,
            NameSiloReplyCodes.AlreadyUnlocked,
            ct);
        if (unlocked.Outcome is not (PanelOperationOutcome.Succeeded or PanelOperationOutcome.AlreadyApplied))
        {
            return unlocked;
        }

        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.RetrieveAuthCode, [new("domain", domain)], ct);
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        LogRefusal(NameSiloOperations.RetrieveAuthCode, reply.Code);
        return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.TransferNotAllowed);
    }

    /// <summary>Reads public WHOIS data with <c>whoisInfo</c>.</summary>
    /// <param name="context">The connection and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The WHOIS data, or <see cref="PanelOperationOutcome.NotFound"/> for a name that is not registered.</returns>
    public async Task<ValueResult<RegistrarWhois, RegistrarRefusalReason>> GetWhoisAsync(RegistrarWhoisContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.DomainName);
        if (domain is null)
        {
            return ValueResult<RegistrarWhois, RegistrarRefusalReason>.NotFound();
        }

        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.WhoisInfo, [new("domain", domain)], ct);
        if (!reply.IsSuccess)
        {
            LogRefusal(NameSiloOperations.WhoisInfo, reply.Code);
            return ValueResult<RegistrarWhois, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
        }

        var registered = string.Equals(NameSiloJson.Text(reply.Body, "registered"), RegisteredValue, StringComparison.OrdinalIgnoreCase);
        var created = NameSiloJson.Date(reply.Body, "created");
        var expires = NameSiloJson.Date(reply.Body, "expires");
        if (!registered || created is null || expires is null)
        {
            return ValueResult<RegistrarWhois, RegistrarRefusalReason>.NotFound();
        }

        // whoisInfo documents no registrant member, so the registrant stays empty rather than invented.
        return ValueResult<RegistrarWhois, RegistrarRefusalReason>.Done(new RegistrarWhois(
            NameSiloJson.Text(reply.Body, "registrar") ?? string.Empty,
            string.Empty,
            created.Value,
            expires.Value));
    }

    /// <summary>Sends an on/off operation whose "already" reply code is documented.</summary>
    /// <param name="context">The domain.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="alreadyCode">The code that means the state was already set.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<OperationResult<RegistrarRefusalReason>> ToggleAsync(
        RegistrarFlagContext context,
        string operation,
        int alreadyCode,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var reply = await _client.SendAsync(context.Connection, operation, [new("domain", domain)], ct);
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        if (reply.Code == alreadyCode)
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        LogRefusal(operation, reply.Code);
        var held = await _lookup.FindAsync(context.Connection, domain, ct);

        return held is null
            ? OperationResult<RegistrarRefusalReason>.NotFound()
            : OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
    }

    /// <summary>Logs a refused call by its code; the reply text is not logged because it can name the domain.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="code">The reply code.</param>
    private void LogRefusal(string operation, int code)
    {
        _logger.LogWarning("NameSilo {Operation} refused with code {Code}", operation, code);
    }
}
