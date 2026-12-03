using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Domains;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Forwarding;

/// <summary>
/// Manages e-mail forwards with <c>listEmailForwards</c>, <c>configureEmailForward</c> and <c>deleteEmailForward</c>.
/// NameSilo has no switch that turns forwarding on or off for a domain, so <see cref="SetEmailForwardingAsync"/> is not
/// supported; forwards are managed one by one.
/// </summary>
internal sealed class NameSiloEmailForwardingService
{
    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Reads domains of the account.</summary>
    private readonly NameSiloDomainLookup _lookup;

    /// <summary>The plugin's log.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NameSiloEmailForwardingService"/> class.</summary>
    /// <param name="client">The API client.</param>
    /// <param name="lookup">Reads domains of the account.</param>
    /// <param name="logger">The plugin's log.</param>
    public NameSiloEmailForwardingService(NameSiloClient client, NameSiloDomainLookup lookup, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _lookup = lookup;
        _logger = logger;
    }

    /// <summary>Answers that the API has no forwarding switch.</summary>
    /// <param name="context">The domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see cref="PanelOperationOutcome.NotFound"/> for a domain the account does not hold, otherwise <see cref="PanelOperationOutcome.NotSupported"/>.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> SetEmailForwardingAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null || await _lookup.FindAsync(context.Connection, domain, ct) is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        return OperationResult<RegistrarRefusalReason>.NotSupported();
    }

    /// <summary>Creates or changes a forward; the same rule already there is a success.</summary>
    /// <param name="context">The domain and the rule.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> SetRuleAsync(RegistrarEmailForwardingRuleContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var local = NameSiloForwardingAddress.LocalPart(context.Rule.Source, domain);
        var destination = NameSiloForwardingAddress.Destination(context.Rule.Destination);
        if (local is null || destination is null)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
        }

        var forwards = await ListAsync(context.Connection, domain, ct);
        if (forwards.Value is not { } existing)
        {
            return forwards.Result;
        }

        if (existing.TryGetValue(local, out var targets)
            && targets.Count == 1
            && string.Equals(targets[0], destination, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        var reply = await _client.SendAsync(
            context.Connection,
            NameSiloOperations.ConfigureEmailForward,
            [new("domain", domain), new("email", local), new("forward1", destination)],
            ct);

        return Answer(NameSiloOperations.ConfigureEmailForward, reply);
    }

    /// <summary>Deletes a forward; one already gone is <see cref="PanelOperationOutcome.AlreadyApplied"/>.</summary>
    /// <param name="context">The domain and the source.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> DeleteRuleAsync(RegistrarEmailForwardingRemovalContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var local = NameSiloForwardingAddress.LocalPart(context.Source, domain);
        if (local is null)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
        }

        var forwards = await ListAsync(context.Connection, domain, ct);
        if (forwards.Value is not { } existing)
        {
            return forwards.Result;
        }

        if (!existing.ContainsKey(local))
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        var reply = await _client.SendAsync(
            context.Connection,
            NameSiloOperations.DeleteEmailForward,
            [new("domain", domain), new("email", local)],
            ct);

        return Answer(NameSiloOperations.DeleteEmailForward, reply);
    }

    /// <summary>Lists the forwards by local part, or answers why they cannot be listed.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The forwards, or the failed outcome.</returns>
    private async Task<(IReadOnlyDictionary<string, IReadOnlyList<string>>? Value, OperationResult<RegistrarRefusalReason> Result)> ListAsync(
        RegistrarConnection connection,
        string domain,
        CancellationToken ct)
    {
        var reply = await _client.SendAsync(connection, NameSiloOperations.ListEmailForwards, [new("domain", domain)], ct);
        if (!reply.IsSuccess)
        {
            _logger.LogWarning("NameSilo {Operation} refused with code {Code}", NameSiloOperations.ListEmailForwards, reply.Code);
            var held = await _lookup.FindAsync(connection, domain, ct);

            return (null, held is null
                ? OperationResult<RegistrarRefusalReason>.NotFound()
                : OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
        }

        var forwards = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var address in NameSiloJson.Items(reply.Body, "addresses"))
        {
            var local = NameSiloForwardingAddress.LocalPart(NameSiloJson.Text(address, "email"), domain);
            if (local is not null)
            {
                forwards[local] = NameSiloJson.Texts(address, "forwards_to");
            }
        }

        return (forwards, OperationResult<RegistrarRefusalReason>.Done());
    }

    /// <summary>Turns the reply of a change into an outcome.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="reply">The reply.</param>
    /// <returns>The outcome.</returns>
    private OperationResult<RegistrarRefusalReason> Answer(string operation, NameSiloReply reply)
    {
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        _logger.LogWarning("NameSilo {Operation} refused with code {Code}", operation, reply.Code);
        return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
    }
}
