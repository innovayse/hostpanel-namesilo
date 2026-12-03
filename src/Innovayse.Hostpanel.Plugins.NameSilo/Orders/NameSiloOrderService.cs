using System.Globalization;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Configuration;
using Innovayse.Hostpanel.Plugins.NameSilo.Contacts;
using Innovayse.Hostpanel.Plugins.NameSilo.Domains;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Orders;

/// <summary>
/// Availability, prices and the paid orders (register, transfer, renew). NameSilo has no idempotency key, so every paid
/// order first reads the domain back from the account: a retry after a lost answer finds the domain and answers
/// <see cref="PanelOperationOutcome.AlreadyApplied"/> instead of paying again.
/// </summary>
internal sealed class NameSiloOrderService
{
    /// <summary>The fewest years an order takes.</summary>
    private const int MinYears = 1;

    /// <summary>The most years an order takes.</summary>
    private const int MaxYears = 10;

    /// <summary>The prefix the API takes for a base64 encoded authorization code.</summary>
    private const string Base64AuthPrefix = "base64:";

    /// <summary>The <c>premium</c> value of a premium name.</summary>
    private const int PremiumFlag = 1;

    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Reads domains of the account.</summary>
    private readonly NameSiloDomainLookup _lookup;

    /// <summary>The plugin's log.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NameSiloOrderService"/> class.</summary>
    /// <param name="client">The API client.</param>
    /// <param name="lookup">Reads domains of the account.</param>
    /// <param name="logger">The plugin's log.</param>
    public NameSiloOrderService(NameSiloClient client, NameSiloDomainLookup lookup, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _lookup = lookup;
        _logger = logger;
    }

    /// <summary>Checks whether a name can be registered.</summary>
    /// <param name="context">The connection and the name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The availability, or a refusal.</returns>
    public async Task<ValueResult<RegistrarAvailability, RegistrarRefusalReason>> CheckAvailabilityAsync(
        RegistrarAvailabilityContext context,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.DomainName);
        if (domain is null)
        {
            return ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Done(
                new RegistrarAvailability(false) { Reason = RegistrarAvailabilityReason.InvalidName });
        }

        var availability = await ReadAvailabilityAsync(context.Connection, domain, ct);

        return availability is null
            ? ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other)
            : ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Done(availability);
    }

    /// <summary>Reads the price list.</summary>
    /// <param name="context">The connection.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One entry per top level domain, priced for one year.</returns>
    public async Task<ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>> GetTldPricingAsync(
        RegistrarPricingContext context,
        CancellationToken ct)
    {
        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.GetPrices, [], ct);
        if (!reply.IsSuccess)
        {
            LogRefusal(NameSiloOperations.GetPrices, reply.Code);
            return ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
        }

        List<RegistrarTldPricing> prices = [];
        foreach (var member in reply.Body.EnumerateObject())
        {
            if (member.Value.ValueKind != JsonValueKind.Object
                || NameSiloJson.Amount(member.Value, "registration") is not { } register
                || NameSiloJson.Amount(member.Value, "transfer") is not { } transfer
                || NameSiloJson.Amount(member.Value, "renew") is not { } renew)
            {
                continue;
            }

            prices.Add(new RegistrarTldPricing(
                member.Name.ToLowerInvariant(),
                NameSiloDefaults.PriceCurrency,
                new Dictionary<int, decimal> { [MinYears] = register },
                new Dictionary<int, decimal> { [MinYears] = transfer },
                new Dictionary<int, decimal> { [MinYears] = renew }));
        }

        return ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>.Done(prices);
    }

    /// <summary>Registers a domain once.</summary>
    /// <param name="context">The order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, <see cref="PanelOperationOutcome.AlreadyApplied"/> when the account already holds it, or a refusal.</returns>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RegisterAsync(
        RegistrarRegisterContext context,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.DomainName);
        if (domain is null)
        {
            return Refused(RegistrarRefusalReason.DomainUnavailable);
        }

        if (context.Years is < MinYears or > MaxYears)
        {
            return Refused(RegistrarRefusalReason.Other);
        }

        var nameservers = NameSiloNameservers.Normalize(context.Nameservers);
        if (nameservers is null)
        {
            return Refused(RegistrarRefusalReason.NameserverInvalid);
        }

        var contact = NameSiloContactFields.ToParameters(context.Contact, context.ExtendedAttributes);
        if (contact is null)
        {
            return Refused(RegistrarRefusalReason.ContactInvalid);
        }

        var held = await _lookup.FindAsync(context.Connection, domain, ct);
        if (held is not null)
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(new RegistrarOrder(domain, held.ExpiresAt, false));
        }

        List<KeyValuePair<string, string>> parameters =
        [
            new("domain", domain),
            new("years", context.Years.ToString(CultureInfo.InvariantCulture)),
            new("private", Bit(context.WhoisPrivacy)),
            new("auto_renew", Bit(context.AutoRenew)),
            .. NameSiloNameservers.ToParameters(nameservers),
            .. contact,
        ];

        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.RegisterDomain, parameters, ct);
        if (NameSiloReplyCodes.IsOrderPlaced(reply.Code))
        {
            LogDefaultsUsed(NameSiloOperations.RegisterDomain, reply.Code);
            var registered = await _lookup.FindAsync(context.Connection, domain, ct);
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Done(new RegistrarOrder(domain, registered?.ExpiresAt, false));
        }

        LogRefusal(NameSiloOperations.RegisterDomain, reply.Code);
        return await RefusedRegistrationAsync(context.Connection, domain, ct);
    }

    /// <summary>Starts a transfer in once.</summary>
    /// <param name="context">The order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A polling order, <see cref="PanelOperationOutcome.AlreadyApplied"/> for a transfer already under way or done, or a refusal.</returns>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> TransferAsync(
        RegistrarTransferContext context,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.DomainName);
        if (domain is null)
        {
            return Refused(RegistrarRefusalReason.Other);
        }

        // transferDomain has no years parameter: a transfer in adds the one year the registry grants.
        if (context.Years != MinYears)
        {
            return Refused(RegistrarRefusalReason.Other);
        }

        if (string.IsNullOrWhiteSpace(context.EppCode))
        {
            return Refused(RegistrarRefusalReason.EppCodeInvalid);
        }

        var contact = NameSiloContactFields.ToParameters(context.Contact, context.ExtendedAttributes);
        if (contact is null)
        {
            return Refused(RegistrarRefusalReason.ContactInvalid);
        }

        var known = await ReadOrderAsync(context.Connection, domain, ct);
        if (known is not null)
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(known);
        }

        List<KeyValuePair<string, string>> parameters =
        [
            new("domain", domain),
            new("auth", Base64AuthPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(context.EppCode))),
            new("private", Bit(context.WhoisPrivacy)),
            .. contact,
        ];

        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.TransferDomain, parameters, ct);
        if (NameSiloReplyCodes.IsOrderPlaced(reply.Code))
        {
            LogDefaultsUsed(NameSiloOperations.TransferDomain, reply.Code);
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Done(new RegistrarOrder(domain, null, true));
        }

        LogRefusal(NameSiloOperations.TransferDomain, reply.Code);
        var raced = await ReadOrderAsync(context.Connection, domain, ct);

        return raced is null
            ? Refused(RegistrarRefusalReason.TransferNotAllowed)
            : ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(raced);
    }

    /// <summary>Renews a domain once.</summary>
    /// <param name="context">The order and the expiry the host held.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, <see cref="PanelOperationOutcome.AlreadyApplied"/> when the expiry already moved, or a refusal.</returns>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RenewAsync(
        RegistrarRenewContext context,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.NotFound();
        }

        if (context.Years is < MinYears or > MaxYears)
        {
            return Refused(RegistrarRefusalReason.Other);
        }

        var held = await _lookup.FindAsync(context.Connection, domain, ct);
        if (held is null)
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.NotFound();
        }

        if (context.CurrentExpiresAt is { } current
            && held.ExpiresAt is { } expires
            && expires.UtcDateTime.Date >= current.UtcDateTime.Date.AddYears(context.Years))
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(new RegistrarOrder(domain, expires, false));
        }

        // Without the expiry the host held, a repeat cannot be told from a new renewal; the host always passes it on a retry.
        var reply = await _client.SendAsync(
            context.Connection,
            NameSiloOperations.RenewDomain,
            [new("domain", domain), new("years", context.Years.ToString(CultureInfo.InvariantCulture))],
            ct);
        if (!reply.IsSuccess)
        {
            LogRefusal(NameSiloOperations.RenewDomain, reply.Code);
            return Refused(RegistrarRefusalReason.Other);
        }

        var renewed = await _lookup.FindAsync(context.Connection, domain, ct);
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Done(new RegistrarOrder(domain, renewed?.ExpiresAt, false));
    }

    /// <summary>Reads whether an order finished: a domain in the account is active, a transfer under way still polls.</summary>
    /// <param name="context">The connection and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order state, or <see cref="PanelOperationOutcome.NotFound"/>.</returns>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> CheckDomainActiveAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.NotFound();
        }

        var order = await ReadOrderAsync(context.Connection, domain, ct);

        return order is null
            ? ValueResult<RegistrarOrder, RegistrarRefusalReason>.NotFound()
            : ValueResult<RegistrarOrder, RegistrarRefusalReason>.Done(order);
    }

    /// <summary>Answers why a registration was refused, after checking that no concurrent call registered it meanwhile.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>An already applied order or a refusal.</returns>
    private async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RefusedRegistrationAsync(
        RegistrarConnection connection,
        string domain,
        CancellationToken ct)
    {
        var held = await _lookup.FindAsync(connection, domain, ct);
        if (held is not null)
        {
            return ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(new RegistrarOrder(domain, held.ExpiresAt, false));
        }

        var availability = await ReadAvailabilityAsync(connection, domain, ct);

        return availability is { IsAvailable: false }
            ? Refused(RegistrarRefusalReason.DomainUnavailable)
            : Refused(RegistrarRefusalReason.Other);
    }

    /// <summary>Reads the order state of a domain: held by the account, or a transfer in under way.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or <see langword="null"/> when NameSilo knows neither.</returns>
    private async Task<RegistrarOrder?> ReadOrderAsync(RegistrarConnection connection, string domain, CancellationToken ct)
    {
        var held = await _lookup.FindAsync(connection, domain, ct);
        if (held is not null)
        {
            return new RegistrarOrder(domain, held.ExpiresAt, false);
        }

        var transfer = await _client.SendAsync(connection, NameSiloOperations.CheckTransferStatus, [new("domain", domain)], ct);

        return transfer.IsSuccess ? new RegistrarOrder(domain, null, true) : null;
    }

    /// <summary>Asks <c>checkRegisterAvailability</c> about one name.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The availability, or <see langword="null"/> when the reply does not mention the name.</returns>
    private async Task<RegistrarAvailability?> ReadAvailabilityAsync(RegistrarConnection connection, string domain, CancellationToken ct)
    {
        var reply = await _client.SendAsync(connection, NameSiloOperations.CheckRegisterAvailability, [new("domains", domain)], ct);
        if (!reply.IsSuccess)
        {
            LogRefusal(NameSiloOperations.CheckRegisterAvailability, reply.Code);
            return null;
        }

        var available = Find(reply.Body, "available", domain);
        if (available is { } entry)
        {
            var premium = NameSiloJson.Integer(entry, "premium") == PremiumFlag;
            var price = NameSiloJson.Amount(entry, "price");

            return new RegistrarAvailability(true)
            {
                Reason = premium ? RegistrarAvailabilityReason.Premium : null,
                PremiumPrice = premium && price is { } amount
                    ? new RegistrarPremiumPrice(NameSiloDefaults.PriceCurrency, amount, null)
                    : null,
            };
        }

        if (Find(reply.Body, "unavailable", domain) is not null)
        {
            return new RegistrarAvailability(false) { Reason = RegistrarAvailabilityReason.Registered };
        }

        if (Find(reply.Body, "invalid", domain) is not null)
        {
            return new RegistrarAvailability(false) { Reason = RegistrarAvailabilityReason.InvalidName };
        }

        return null;
    }

    /// <summary>Finds a name in one list of the availability reply, whether the list holds objects or bare names.</summary>
    /// <param name="reply">The <c>reply</c> object.</param>
    /// <param name="list">The list member.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    private static JsonElement? Find(JsonElement reply, string list, string domain)
    {
        foreach (var item in NameSiloJson.Items(reply, list))
        {
            var name = item.ValueKind == JsonValueKind.String ? item.GetString() : NameSiloJson.Text(item, "domain");
            if (string.Equals(name?.Trim(), domain, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Builds a refusal.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The result.</returns>
    private static ValueResult<RegistrarOrder, RegistrarRefusalReason> Refused(RegistrarRefusalReason reason)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Refused(reason);
    }

    /// <summary>Writes a flag as the API's <c>1</c> or <c>0</c>.</summary>
    /// <param name="value">The flag.</param>
    /// <returns>The text.</returns>
    private static string Bit(bool value)
    {
        return value ? "1" : "0";
    }

    /// <summary>Logs an order NameSilo placed with account defaults instead of what was sent.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="code">The reply code.</param>
    private void LogDefaultsUsed(string operation, int code)
    {
        if (code != NameSiloReplyCodes.Success)
        {
            _logger.LogWarning("NameSilo {Operation} placed the order with account defaults, code {Code}", operation, code);
        }
    }

    /// <summary>Logs a refused call by its code; the reply text is not logged because it can name the domain or a contact.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="code">The reply code.</param>
    private void LogRefusal(string operation, int code)
    {
        _logger.LogWarning("NameSilo {Operation} refused with code {Code}", operation, code);
    }
}
