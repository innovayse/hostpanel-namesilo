using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Configuration;
using Innovayse.Hostpanel.Plugins.NameSilo.Contacts;
using Innovayse.Hostpanel.Plugins.NameSilo.Dns;
using Innovayse.Hostpanel.Plugins.NameSilo.Domains;
using Innovayse.Hostpanel.Plugins.NameSilo.Forwarding;
using Innovayse.Hostpanel.Plugins.NameSilo.Orders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo;

/// <summary>
/// The NameSilo registrar plugin. It answers the host's registrar contract and hands each operation to the service of its
/// area. Every call carries the account as a <see cref="RegistrarConnection"/>, so the plugin keeps no state between calls.
/// A connection without an API key, or in test mode without a sandbox address, is refused before any request, so the live
/// API is never called in test mode.
/// </summary>
public sealed class NameSiloRegistrarPlugin
    : RegistrarProviderBase, IRegistrarWhoisPlugin, IRegistrarEmailForwardingPlugin
{
    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Availability, prices and paid orders.</summary>
    private readonly NameSiloOrderService _orders;

    /// <summary>Nameservers, lock, renewal, privacy, outgoing transfer and WHOIS.</summary>
    private readonly NameSiloDomainService _domains;

    /// <summary>Domain contacts.</summary>
    private readonly NameSiloContactService _contacts;

    /// <summary>DNS records.</summary>
    private readonly NameSiloDnsService _dns;

    /// <summary>E-mail forwards.</summary>
    private readonly NameSiloEmailForwardingService _forwarding;

    /// <summary>Initializes a new instance of the <see cref="NameSiloRegistrarPlugin"/> class; the host calls this one.</summary>
    /// <param name="configuration">This plugin's settings.</param>
    /// <param name="logger">The plugin's log.</param>
    /// <param name="transport">The host's transport; the only way the plugin reaches the network.</param>
    public NameSiloRegistrarPlugin(IConfiguration configuration, ILogger<NameSiloRegistrarPlugin> logger, IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System, NameSiloClientOptions.Default)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="NameSiloRegistrarPlugin"/> class with a clock and API options.</summary>
    /// <param name="configuration">This plugin's settings.</param>
    /// <param name="logger">The plugin's log.</param>
    /// <param name="transport">The host's transport.</param>
    /// <param name="timeProvider">The clock behind the request deadlines.</param>
    /// <param name="options">The live address and the deadline.</param>
    internal NameSiloRegistrarPlugin(
        IConfiguration configuration,
        ILogger logger,
        IPanelTransport transport,
        TimeProvider timeProvider,
        NameSiloClientOptions options)
        : base(NameSiloDefaults.PluginId, configuration, logger)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(options);

        _client = new NameSiloClient(transport, new PluginHttp(timeProvider), options, logger);
        var lookup = new NameSiloDomainLookup(_client);
        _orders = new NameSiloOrderService(_client, lookup, logger);
        _domains = new NameSiloDomainService(_client, lookup, logger);
        _contacts = new NameSiloContactService(_client, lookup, logger);
        _dns = new NameSiloDnsService(_client, lookup, logger);
        _forwarding = new NameSiloEmailForwardingService(_client, lookup, logger);
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarAvailability, RegistrarRefusalReason>> CheckAvailabilityAsync(RegistrarAvailabilityContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection)
            ? _orders.CheckAvailabilityAsync(context, ct)
            : Task.FromResult(ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RegisterAsync(RegistrarRegisterContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _orders.RegisterAsync(context, ct) : RefusedOrder();
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> TransferAsync(RegistrarTransferContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _orders.TransferAsync(context, ct) : RefusedOrder();
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RenewAsync(RegistrarRenewContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _orders.RenewAsync(context, ct) : RefusedOrder();
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> CheckDomainActiveAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _orders.CheckDomainActiveAsync(context, ct) : RefusedOrder();
    }

    /// <summary>NameSilo's API has no operation that cancels a transfer in.</summary>
    /// <param name="context">The domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see cref="PanelOperationOutcome.NotSupported"/>.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> CancelTransferAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Task.FromResult(OperationResult<RegistrarRefusalReason>.NotSupported());
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> InitiateOutgoingTransferAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _domains.InitiateOutgoingTransferAsync(context, ct) : RefusedAction();
    }

    /// <summary>
    /// NameSilo's <c>retrieveAuthCode</c> e-mails the code to the administrative contact and never returns it, so the plugin
    /// cannot read it; <see cref="InitiateOutgoingTransferAsync"/> sends it.
    /// </summary>
    /// <param name="context">The domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see cref="PanelOperationOutcome.NotSupported"/>.</returns>
    public Task<ValueResult<RegistrarEppCode, RegistrarRefusalReason>> GetEppCodeAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Task.FromResult(ValueResult<RegistrarEppCode, RegistrarRefusalReason>.NotSupported());
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> SetNameserversAsync(RegistrarNameserversContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _domains.SetNameserversAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> SetAutoRenewAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _domains.SetAutoRenewAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> SetWhoisPrivacyAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _domains.SetWhoisPrivacyAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> SetRegistrarLockAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _domains.SetRegistrarLockAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarContact, RegistrarRefusalReason>> GetContactAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection)
            ? _contacts.GetContactAsync(context, ct)
            : Task.FromResult(ValueResult<RegistrarContact, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> SetContactAsync(RegistrarContactContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _contacts.SetContactAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> GetDnsRecordsAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection)
            ? _dns.GetDnsRecordsAsync(context, ct)
            : Task.FromResult(ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> AddDnsRecordAsync(RegistrarDnsRecordContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _dns.AddDnsRecordAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> UpdateDnsRecordAsync(RegistrarDnsRecordUpdateContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _dns.UpdateDnsRecordAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> DeleteDnsRecordAsync(RegistrarDnsRecordRemovalContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _dns.DeleteDnsRecordAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>> GetTldPricingAsync(RegistrarPricingContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection)
            ? _orders.GetTldPricingAsync(context, ct)
            : Task.FromResult(ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }

    /// <inheritdoc />
    public async Task<PanelConnectionTestResult> TestConnectionAsync(RegistrarTestConnectionContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!IsConfigured(context.Connection))
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured);
        }

        try
        {
            var reply = await _client.SendAsync(context.Connection, NameSiloOperations.GetAccountBalance, [], ct);
            if (reply.IsSuccess)
            {
                return PanelConnectionTestResult.Connected(null, null);
            }

            Logger.LogWarning("NameSilo connection test refused with code {Code}", reply.Code);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.AuthenticationFailed);
        }
        catch (Exception ex) when (ex is PluginHttpException or NameSiloApiException)
        {
            // The message is fixed text with no address or key; the type is enough to tell the faults apart.
            Logger.LogWarning("NameSilo connection test could not reach the API: {Fault}", ex.GetType().Name);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }

    /// <inheritdoc />
    public Task<ValueResult<RegistrarWhois, RegistrarRefusalReason>> GetWhoisAsync(RegistrarWhoisContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection)
            ? _domains.GetWhoisAsync(context, ct)
            : Task.FromResult(ValueResult<RegistrarWhois, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> SetEmailForwardingAsync(RegistrarFlagContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _forwarding.SetEmailForwardingAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> AddEmailForwardingRuleAsync(RegistrarEmailForwardingRuleContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _forwarding.SetRuleAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> UpdateEmailForwardingRuleAsync(RegistrarEmailForwardingRuleContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _forwarding.SetRuleAsync(context, ct) : RefusedAction();
    }

    /// <inheritdoc />
    public Task<OperationResult<RegistrarRefusalReason>> DeleteEmailForwardingRuleAsync(RegistrarEmailForwardingRemovalContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        return IsConfigured(context.Connection) ? _forwarding.DeleteRuleAsync(context, ct) : RefusedAction();
    }

    /// <summary>Tells whether a connection can be used.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <returns><see langword="true"/> when requests can be sent.</returns>
    private bool IsConfigured(RegistrarConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (_client.IsConfigured(connection))
        {
            return true;
        }

        Logger.LogWarning("NameSilo is not configured: an API key, and in test mode an HTTPS sandbox address, are required");
        return false;
    }

    /// <summary>Refuses an order on a connection that is not configured.</summary>
    /// <returns>The refusal.</returns>
    private static Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RefusedOrder()
    {
        return Task.FromResult(ValueResult<RegistrarOrder, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }

    /// <summary>Refuses a change on a connection that is not configured.</summary>
    /// <returns>The refusal.</returns>
    private static Task<OperationResult<RegistrarRefusalReason>> RefusedAction()
    {
        return Task.FromResult(OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other));
    }
}
