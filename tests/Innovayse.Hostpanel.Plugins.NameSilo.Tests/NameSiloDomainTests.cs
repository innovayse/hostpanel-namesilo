using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests;

public sealed class NameSiloDomainTests : IAsyncLifetime
{
    private StubHttpServer _server = null!;

    public async Task InitializeAsync()
    {
        _server = await StubHttpServer.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task SetRegistrarLock_on_an_already_locked_domain_is_already_applied()
    {
        _server.Enqueue(NameSiloOperations.DomainLock, NameSiloFixtures.AlreadyLocked);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.SetRegistrarLockAsync(
            new RegistrarFlagContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, true), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
    }

    [Fact]
    public async Task SetNameservers_with_the_same_set_sends_no_change()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.SetNameserversAsync(
            new RegistrarNameserversContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, ["ns2.namesilo.com", "NS1.NAMESILO.COM"]),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        _server.Calls(NameSiloOperations.ChangeNameServers).Should().Be(0);
    }

    [Fact]
    public async Task SetNameservers_refuses_a_single_nameserver_before_any_request()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.SetNameserversAsync(
            new RegistrarNameserversContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, ["ns1.example.test"]),
            CancellationToken.None);

        result.Reason.Should().Be(RegistrarRefusalReason.NameserverInvalid);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task SetWhoisPrivacy_already_on_is_already_applied()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.SetWhoisPrivacyAsync(
            new RegistrarFlagContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, true), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        _server.Calls(NameSiloOperations.AddPrivacy).Should().Be(0);
    }

    [Fact]
    public async Task GetEppCode_is_not_supported_because_the_api_only_emails_it()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.GetEppCodeAsync(
            new RegistrarDomainContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotSupported);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDnsRecords_maps_the_documented_list_relative_to_the_domain()
    {
        _server.Enqueue(NameSiloOperations.DnsListRecords, NameSiloFixtures.DnsRecords);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.GetDnsRecordsAsync(
            new RegistrarDomainContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain), CancellationToken.None);

        // The documented sample's first record holds the placeholder address 55.555.55.55, which is not an address.
        result.Value.Should().BeEquivalentTo(new[]
        {
            new RegistrarDnsRecord("1a2b3c4d5e6g", RegistrarDnsRecordType.A, "@", "192.0.2.10", 7207, null),
            new RegistrarDnsRecord("1a2b3c4d5e6h", RegistrarDnsRecordType.Mx, "@", "mx1.namesilo.com", 7207, 10),
        });
    }

    [Fact]
    public async Task DeleteDnsRecord_of_a_record_already_gone_is_already_applied()
    {
        _server.Enqueue(NameSiloOperations.DnsListRecords, NameSiloFixtures.DnsRecords);
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var gone = new RegistrarDnsRecord(null, RegistrarDnsRecordType.A, "www", "192.0.2.99", 3600, null);

        var result = await plugin.DeleteDnsRecordAsync(
            new RegistrarDnsRecordRemovalContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, gone), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        _server.Calls(NameSiloOperations.DnsDeleteRecord).Should().Be(0);
    }

    [Fact]
    public async Task AddDnsRecord_sends_the_host_without_the_domain()
    {
        _server.Enqueue(NameSiloOperations.DnsListRecords, NameSiloFixtures.DnsRecords);
        _server.Enqueue(NameSiloOperations.DnsAddRecord, """
            {"request":{"operation":"dnsAddRecord","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success","record_id":"1a2b3c4d5e"}}
            """);
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var record = new RegistrarDnsRecord(null, RegistrarDnsRecordType.Txt, "_dmarc", "v=DMARC1; p=none", 3600, null);

        var result = await plugin.AddDnsRecordAsync(
            new RegistrarDnsRecordContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, record), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        var call = _server.Requests.Single(request => request.Operation == NameSiloOperations.DnsAddRecord);
        call.Parameter("rrtype").Should().Be("TXT");
        call.Parameter("rrhost").Should().Be("_dmarc");
        call.Parameter("rrvalue").Should().Be("v=DMARC1; p=none");
        call.Parameter("rrttl").Should().Be("3600");
    }

    [Fact]
    public async Task AddDnsRecord_of_an_srv_record_is_not_supported()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var record = new RegistrarDnsRecord(null, RegistrarDnsRecordType.Srv, "_sip._tcp", "10 5060 sip.example.test", 3600, 10);

        var result = await plugin.AddDnsRecordAsync(
            new RegistrarDnsRecordContext(NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, record), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotSupported);
        _server.Requests.Should().BeEmpty();
    }
}
