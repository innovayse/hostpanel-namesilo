using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Domains;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Contacts;

/// <summary>
/// Reads and changes the contacts of a domain. NameSilo keeps contacts as account profiles that many domains can share,
/// so a change never edits a profile in place (that would change every other domain on it): it creates a profile with
/// <c>contactAdd</c> and assigns it to the domain's roles with <c>contactDomainAssociate</c>.
/// </summary>
internal sealed class NameSiloContactService
{
    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Reads domains of the account.</summary>
    private readonly NameSiloDomainLookup _lookup;

    /// <summary>The plugin's log.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NameSiloContactService"/> class.</summary>
    /// <param name="client">The API client.</param>
    /// <param name="lookup">Reads domains of the account.</param>
    /// <param name="logger">The plugin's log.</param>
    public NameSiloContactService(NameSiloClient client, NameSiloDomainLookup lookup, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _lookup = lookup;
        _logger = logger;
    }

    /// <summary>Reads the registrant of a domain.</summary>
    /// <param name="context">The domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrant, <see cref="PanelOperationOutcome.NotFound"/>, or a refusal.</returns>
    public async Task<ValueResult<RegistrarContact, RegistrarRefusalReason>> GetContactAsync(RegistrarDomainContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return ValueResult<RegistrarContact, RegistrarRefusalReason>.NotFound();
        }

        var held = await _lookup.FindAsync(context.Connection, domain, ct);
        if (held is null)
        {
            return ValueResult<RegistrarContact, RegistrarRefusalReason>.NotFound();
        }

        var contact = held.RegistrantContactId is { } id ? await ReadProfileAsync(context.Connection, id, ct) : null;

        return contact is null
            ? ValueResult<RegistrarContact, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other)
            : ValueResult<RegistrarContact, RegistrarRefusalReason>.Done(contact);
    }

    /// <summary>Sets the contacts of a domain; a registrant that already holds the same details is a success.</summary>
    /// <param name="context">The domain, the registrant and the role contacts.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> SetContactAsync(RegistrarContactContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var registrant = context.Contact;
        var roles = new Dictionary<string, RegistrarContact>(StringComparer.Ordinal)
        {
            ["registrant"] = registrant,
            ["administrative"] = context.RoleContacts.AdminOr(registrant),
            ["technical"] = context.RoleContacts.TechnicalOr(registrant),
            ["billing"] = context.RoleContacts.BillingOr(registrant),
        };

        foreach (var contact in roles.Values)
        {
            if (NameSiloContactFields.ToParameters(contact, context.ExtendedAttributes) is null)
            {
                return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.ContactInvalid);
            }
        }

        var held = await _lookup.FindAsync(context.Connection, domain, ct);
        if (held is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        var current = held.RegistrantContactId is { } currentId ? await ReadProfileAsync(context.Connection, currentId, ct) : null;
        if (current is not null && context.RoleContacts == RegistrarRoleContacts.None && NameSiloContactFields.SameDetails(current, registrant))
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        List<KeyValuePair<string, string>> association = [new("domain", domain)];
        // One profile per distinct contact: a role that falls back to the registrant shares the registrant's profile.
        var created = new Dictionary<RegistrarContact, string>(ReferenceEqualityComparer.Instance);
        foreach (var (role, contact) in roles)
        {
            if (!created.TryGetValue(contact, out var id))
            {
                var added = await AddProfileAsync(context.Connection, contact, context.ExtendedAttributes, ct);
                if (added is null)
                {
                    return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.ContactInvalid);
                }

                id = added;
                created[contact] = id;
            }

            association.Add(new(role, id));
        }

        var reply = await _client.SendAsync(context.Connection, NameSiloOperations.ContactDomainAssociate, association, ct);
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        _logger.LogWarning("NameSilo {Operation} refused with code {Code}", NameSiloOperations.ContactDomainAssociate, reply.Code);
        return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.ContactInvalid);
    }

    /// <summary>Reads one contact profile with <c>contactList</c>.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="contactId">The profile id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The contact, or <see langword="null"/>.</returns>
    private async Task<RegistrarContact?> ReadProfileAsync(RegistrarConnection connection, string contactId, CancellationToken ct)
    {
        var reply = await _client.SendAsync(connection, NameSiloOperations.ContactList, [new("contact_id", contactId)], ct);
        if (!reply.IsSuccess)
        {
            _logger.LogWarning("NameSilo {Operation} refused with code {Code}", NameSiloOperations.ContactList, reply.Code);
            return null;
        }

        var entry = NameSiloJson.Items(reply.Body, "contact")
            .FirstOrDefault(item => string.Equals(NameSiloJson.Text(item, "contact_id"), contactId, StringComparison.Ordinal));

        return entry.ValueKind == JsonValueKind.Object ? NameSiloContactFields.FromEntry(entry) : null;
    }

    /// <summary>Creates a contact profile.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="contact">The contact.</param>
    /// <param name="extended">The registry specific attributes.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The new profile id, or <see langword="null"/> when NameSilo refused it.</returns>
    private async Task<string?> AddProfileAsync(
        RegistrarConnection connection,
        RegistrarContact contact,
        IReadOnlyDictionary<string, string> extended,
        CancellationToken ct)
    {
        var parameters = NameSiloContactFields.ToParameters(contact, extended);
        if (parameters is null)
        {
            return null;
        }

        var reply = await _client.SendAsync(connection, NameSiloOperations.ContactAdd, parameters, ct);
        var id = reply.IsSuccess ? NameSiloJson.Text(reply.Body, "contact_id") : null;
        if (string.IsNullOrWhiteSpace(id))
        {
            _logger.LogWarning("NameSilo {Operation} refused with code {Code}", NameSiloOperations.ContactAdd, reply.Code);
            return null;
        }

        return id;
    }
}
