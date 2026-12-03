using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Domains;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Dns;

/// <summary>
/// Manages the DNS records of a domain on NameSilo's nameservers. The host holds no record ids, so every change lists the
/// records first and finds the one meant by type, host and value; that read also makes each change repeatable.
/// </summary>
internal sealed class NameSiloDnsService
{
    /// <summary>The API client.</summary>
    private readonly NameSiloClient _client;

    /// <summary>Reads domains of the account.</summary>
    private readonly NameSiloDomainLookup _lookup;

    /// <summary>The plugin's log.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NameSiloDnsService"/> class.</summary>
    /// <param name="client">The API client.</param>
    /// <param name="lookup">Reads domains of the account.</param>
    /// <param name="logger">The plugin's log.</param>
    public NameSiloDnsService(NameSiloClient client, NameSiloDomainLookup lookup, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _lookup = lookup;
        _logger = logger;
    }

    /// <summary>Lists the records the plugin manages.</summary>
    /// <param name="context">The domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The records, <see cref="PanelOperationOutcome.NotFound"/>, or a refusal.</returns>
    public async Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> GetDnsRecordsAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.NotFound();
        }

        return await ListAsync(context.Connection, domain, ct);
    }

    /// <summary>Adds a record; the same record already there is a success.</summary>
    /// <param name="context">The domain and the record.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> AddDnsRecordAsync(RegistrarDnsRecordContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        if (!NameSiloDnsRecords.IsManaged(context.Record.Type))
        {
            return OperationResult<RegistrarRefusalReason>.NotSupported();
        }

        var record = NameSiloDnsRecords.Normalize(context.Record);
        if (record is null)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        var listed = await ListAsync(context.Connection, domain, ct);
        if (listed.Value is not { } records)
        {
            return ToOperation(listed);
        }

        if (records.Any(existing => NameSiloDnsRecords.SameContent(existing, record, compareTtl: true)))
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        List<KeyValuePair<string, string>> parameters =
        [
            new("domain", domain),
            new("rrtype", NameSiloDnsRecords.TypeName(record.Type)),
            .. NameSiloDnsRecords.ContentParameters(record),
        ];

        return await ChangeAsync(context.Connection, NameSiloOperations.DnsAddRecord, parameters, ct);
    }

    /// <summary>Changes a record's content; the updated content already there is a success.</summary>
    /// <param name="context">The domain, the record as it is and as it should be.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> UpdateDnsRecordAsync(RegistrarDnsRecordUpdateContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        if (!NameSiloDnsRecords.IsManaged(context.Current.Type) || !NameSiloDnsRecords.IsManaged(context.Updated.Type))
        {
            return OperationResult<RegistrarRefusalReason>.NotSupported();
        }

        var current = NameSiloDnsRecords.Normalize(context.Current);
        var updated = NameSiloDnsRecords.Normalize(context.Updated);

        // dnsUpdateRecord has no rrtype: the type of a record cannot change.
        if (current is null || updated is null || current.Type != updated.Type)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        var listed = await ListAsync(context.Connection, domain, ct);
        if (listed.Value is not { } records)
        {
            return ToOperation(listed);
        }

        if (records.Any(existing => NameSiloDnsRecords.SameContent(existing, updated, compareTtl: true)))
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        var target = Find(records, current, context.Current.Id);
        if (target?.Id is not { } recordId)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        List<KeyValuePair<string, string>> parameters =
        [
            new("domain", domain),
            new("rrid", recordId),
            .. NameSiloDnsRecords.ContentParameters(updated),
        ];

        return await ChangeAsync(context.Connection, NameSiloOperations.DnsUpdateRecord, parameters, ct);
    }

    /// <summary>Deletes a record; a record already gone is <see cref="PanelOperationOutcome.AlreadyApplied"/>.</summary>
    /// <param name="context">The domain and the record.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> DeleteDnsRecordAsync(RegistrarDnsRecordRemovalContext context, CancellationToken ct)
    {
        var domain = NameSiloDomainName.Normalize(context.Domain.Name);
        if (domain is null)
        {
            return OperationResult<RegistrarRefusalReason>.NotFound();
        }

        if (!NameSiloDnsRecords.IsManaged(context.Record.Type))
        {
            return OperationResult<RegistrarRefusalReason>.NotSupported();
        }

        var record = NameSiloDnsRecords.Normalize(context.Record);
        if (record is null)
        {
            return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        var listed = await ListAsync(context.Connection, domain, ct);
        if (listed.Value is not { } records)
        {
            return ToOperation(listed);
        }

        if (Find(records, record, context.Record.Id)?.Id is not { } recordId)
        {
            return OperationResult<RegistrarRefusalReason>.AlreadyDone();
        }

        return await ChangeAsync(
            context.Connection,
            NameSiloOperations.DnsDeleteRecord,
            [new("domain", domain), new("rrid", recordId)],
            ct);
    }

    /// <summary>Lists the managed records, or answers why they cannot be listed.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="domain">The normalized domain name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The records, <see cref="PanelOperationOutcome.NotFound"/>, or a refusal.</returns>
    private async Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> ListAsync(
        RegistrarConnection connection,
        string domain,
        CancellationToken ct)
    {
        var reply = await _client.SendAsync(connection, NameSiloOperations.DnsListRecords, [new("domain", domain)], ct);
        if (reply.IsSuccess)
        {
            IReadOnlyList<RegistrarDnsRecord> records = NameSiloJson.Items(reply.Body, "resource_record")
                .Select(entry => NameSiloDnsRecords.FromEntry(entry, domain))
                .OfType<RegistrarDnsRecord>()
                .ToList();

            return ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.Done(records);
        }

        _logger.LogWarning("NameSilo {Operation} refused with code {Code}", NameSiloOperations.DnsListRecords, reply.Code);
        var held = await _lookup.FindAsync(connection, domain, ct);

        return held is null
            ? ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.NotFound()
            : ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.Other);
    }

    /// <summary>Sends a record change.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<OperationResult<RegistrarRefusalReason>> ChangeAsync(
        RegistrarConnection connection,
        string operation,
        IReadOnlyList<KeyValuePair<string, string>> parameters,
        CancellationToken ct)
    {
        var reply = await _client.SendAsync(connection, operation, parameters, ct);
        if (reply.IsSuccess)
        {
            return OperationResult<RegistrarRefusalReason>.Done();
        }

        _logger.LogWarning("NameSilo {Operation} refused with code {Code}", operation, reply.Code);
        return OperationResult<RegistrarRefusalReason>.Refused(RegistrarRefusalReason.DnsRecordInvalid);
    }

    /// <summary>Finds a record by its id when the host passed one, otherwise by content.</summary>
    /// <param name="records">The listed records.</param>
    /// <param name="record">The normalized record.</param>
    /// <param name="id">The id the host passed, if any.</param>
    /// <returns>The listed record, or <see langword="null"/>.</returns>
    private static RegistrarDnsRecord? Find(IReadOnlyList<RegistrarDnsRecord> records, RegistrarDnsRecord record, string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && records.FirstOrDefault(existing => existing.Id == id) is { } byId)
        {
            return byId;
        }

        return records.FirstOrDefault(existing => NameSiloDnsRecords.SameContent(existing, record, compareTtl: false));
    }

    /// <summary>Turns a failed listing into the outcome of a change.</summary>
    /// <param name="listed">The failed listing.</param>
    /// <returns>The same outcome and reason.</returns>
    private static OperationResult<RegistrarRefusalReason> ToOperation(ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason> listed)
    {
        return new OperationResult<RegistrarRefusalReason>(listed.Outcome, listed.Reason);
    }
}
