using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Fakes;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests;

public sealed class NameSiloOrderTests : IAsyncLifetime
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
    public async Task CheckAvailability_reads_the_documented_available_list()
    {
        _server.Enqueue(NameSiloOperations.CheckRegisterAvailability, NameSiloFixtures.Availability);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(NameSiloFixtures.Connection, NameSiloFixtures.Domain), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value!.IsAvailable.Should().BeTrue();
        result.Value.PremiumPrice.Should().BeNull();
        _server.Requests.Single().Method.Should().Be("GET");
        _server.Requests.Single().Parameter("domains").Should().Be(NameSiloFixtures.Domain);
    }

    [Fact]
    public async Task CheckAvailability_reads_a_single_unavailable_entry()
    {
        _server.Enqueue(NameSiloOperations.CheckRegisterAvailability, NameSiloFixtures.Unavailable);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(NameSiloFixtures.Connection, NameSiloFixtures.Domain), CancellationToken.None);

        result.Value!.IsAvailable.Should().BeFalse();
        result.Value.Reason.Should().Be(RegistrarAvailabilityReason.Registered);
    }

    [Fact]
    public async Task CheckAvailability_answers_an_invalid_name_without_calling_the_api()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(NameSiloFixtures.Connection, "bad name&key=x.com"), CancellationToken.None);

        result.Value!.Reason.Should().Be(RegistrarAvailabilityReason.InvalidName);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Register_places_one_order_and_reads_the_expiry_back()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        _server.Enqueue(NameSiloOperations.RegisterDomain, NameSiloFixtures.RegisterSuccess);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.RegisterAsync(NameSiloFixtures.Registration(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value!.RegistrarRef.Should().Be(NameSiloFixtures.Domain);
        result.Value.ExpiresAt.Should().Be(new DateTimeOffset(2017, 1, 11, 0, 0, 0, TimeSpan.Zero));
        result.Value.RequiresPolling.Should().BeFalse();

        var order = _server.Requests.Single(call => call.Operation == NameSiloOperations.RegisterDomain);
        order.Parameter("domain").Should().Be(NameSiloFixtures.Domain);
        order.Parameter("years").Should().Be("2");
        order.Parameter("private").Should().Be("1");
        order.Parameter("ns1").Should().Be("ns1.example.test");
        order.Parameter("ph").Should().Be("+1.4805555555");
        order.Parameter("version").Should().Be("1");
        order.Parameter("type").Should().Be("json");
    }

    [Fact]
    public async Task Register_retry_after_a_timeout_never_registers_twice()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        _server.Enqueue(NameSiloOperations.RegisterDomain, new StubReply(HttpStatusCode.OK, NameSiloFixtures.RegisterSuccess, TimeSpan.FromSeconds(5)));
        var logger = new RecordingLogger();
        var plugin = NameSiloFixtures.CreatePlugin(_server, logger, TimeSpan.FromMilliseconds(500));

        var first = async () => await plugin.RegisterAsync(NameSiloFixtures.Registration(), CancellationToken.None);
        var thrown = await first.Should().ThrowAsync<PluginHttpException>();
        thrown.Which.Fault.Should().Be(PluginHttpFault.TimedOut);
        thrown.Which.Message.Should().NotContain(NameSiloFixtures.ApiKey);

        var retry = await plugin.RegisterAsync(NameSiloFixtures.Registration(), CancellationToken.None);

        retry.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        retry.Value!.RegistrarRef.Should().Be(NameSiloFixtures.Domain);
        _server.Calls(NameSiloOperations.RegisterDomain).Should().Be(1);
        logger.Lines.Should().NotContain(line => line.Contains(NameSiloFixtures.ApiKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Register_of_a_domain_the_account_holds_is_already_applied_without_an_order()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        await RegistrarContract.AssertRegisterIsIdempotentAsync(plugin, NameSiloFixtures.Registration());

        _server.Calls(NameSiloOperations.RegisterDomain).Should().Be(0);
    }

    [Fact]
    public async Task Register_refused_by_a_vendor_error_code_answers_a_reason_not_the_vendor_text()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.RegisterDomain, NameSiloFixtures.RegisterRefused);
        _server.Enqueue(NameSiloOperations.CheckRegisterAvailability, NameSiloFixtures.Unavailable);
        var logger = new RecordingLogger();
        var plugin = NameSiloFixtures.CreatePlugin(_server, logger);

        var result = await plugin.RegisterAsync(NameSiloFixtures.Registration(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(RegistrarRefusalReason.DomainUnavailable);
        logger.Lines.Should().NotContain(line => line.Contains("Invalid domain", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Register_with_a_contact_that_breaks_a_limit_is_refused_before_any_request()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var context = NameSiloFixtures.Registration() with
        {
            Contact = NameSiloFixtures.Contact with { Phone = "555 0100" },
        };

        var result = await plugin.RegisterAsync(context, CancellationToken.None);

        result.Reason.Should().Be(RegistrarRefusalReason.ContactInvalid);
        _server.Requests.Should().BeEmpty();
    }

    /// <summary>The structured phone number is sent as +CC.NSN, whatever free text the host also stores.</summary>
    [Fact]
    public async Task Register_sends_the_structured_phone_number_in_the_vendor_format()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        _server.Enqueue(NameSiloOperations.RegisterDomain, NameSiloFixtures.RegisterSuccess);
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var context = NameSiloFixtures.Registration() with
        {
            Contact = NameSiloFixtures.Contact with { Phone = "(374) 10-123456", PhoneNumber = RegistrarPhone.Create(374, "10123456") },
        };

        var result = await plugin.RegisterAsync(context, CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        _server.Requests.Single(call => call.Operation == NameSiloOperations.RegisterDomain).Parameter("ph").Should().Be("+374.10123456");
    }

    /// <summary>A retried transfer after a lost answer finds the transfer under way and does not order again.</summary>
    [Fact]
    public async Task Transfer_retry_after_a_timeout_never_orders_twice_and_never_logs_the_code()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.CheckTransferStatus, NameSiloFixtures.NoTransfer);
        _server.Enqueue(NameSiloOperations.TransferDomain, new StubReply(HttpStatusCode.OK, NameSiloFixtures.TransferSuccess, TimeSpan.FromSeconds(5)));
        var logger = new RecordingLogger();
        var plugin = NameSiloFixtures.CreatePlugin(_server, logger, TimeSpan.FromMilliseconds(500));
        const string epp = "s3cret&Epp=code";
        var context = new RegistrarTransferContext(NameSiloFixtures.Connection, NameSiloFixtures.Domain, epp, false, NameSiloFixtures.Contact);

        var first = async () => await plugin.TransferAsync(context, CancellationToken.None);
        var thrown = await first.Should().ThrowAsync<PluginHttpException>();
        thrown.Which.Message.Should().NotContain(epp).And.NotContain(NameSiloFixtures.ApiKey);

        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.CheckTransferStatus, NameSiloFixtures.TransferSuccess);
        var retry = await plugin.TransferAsync(context, CancellationToken.None);

        retry.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        _server.Calls(NameSiloOperations.TransferDomain).Should().Be(1);
        logger.Lines.Should().NotContain(line => line.Contains(epp, StringComparison.Ordinal)
            || line.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(epp)), StringComparison.Ordinal)
            || line.Contains(NameSiloFixtures.ApiKey, StringComparison.Ordinal));
    }

    /// <summary>A transfer without an authorization code is refused before any request.</summary>
    [Fact]
    public async Task Transfer_without_an_epp_code_is_refused_before_any_request()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.TransferAsync(
            new RegistrarTransferContext(NameSiloFixtures.Connection, NameSiloFixtures.Domain, " ", false, NameSiloFixtures.Contact),
            CancellationToken.None);

        result.Reason.Should().Be(RegistrarRefusalReason.EppCodeInvalid);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Register_when_the_api_cannot_be_reached_throws_so_the_order_stays_pending()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        await _server.DisposeAsync();

        var act = async () => await plugin.RegisterAsync(NameSiloFixtures.Registration(), CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<PluginHttpException>();
        thrown.Which.Message.Should().NotContain(NameSiloFixtures.ApiKey);
    }

    [Fact]
    public async Task Transfer_sends_the_code_base64_encoded_and_polls()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainNotHeld);
        _server.Enqueue(NameSiloOperations.CheckTransferStatus, NameSiloFixtures.NoTransfer);
        _server.Enqueue(NameSiloOperations.TransferDomain, NameSiloFixtures.TransferSuccess);
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        const string epp = "a&b=c+d";

        var result = await plugin.TransferAsync(
            new RegistrarTransferContext(NameSiloFixtures.Connection, NameSiloFixtures.Domain, epp, false, NameSiloFixtures.Contact),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value!.RequiresPolling.Should().BeTrue();
        _server.Requests.Single(call => call.Operation == NameSiloOperations.TransferDomain).Parameter("auth")
            .Should().Be("base64:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(epp)));
    }

    [Fact]
    public async Task Renew_after_the_expiry_already_moved_is_already_applied_without_an_order()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var context = new RegistrarRenewContext(
            NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, 1, new DateTimeOffset(2016, 1, 11, 0, 0, 0, TimeSpan.Zero));

        await RegistrarContract.AssertRenewIsIdempotentAsync(plugin, context);

        _server.Calls(NameSiloOperations.RenewDomain).Should().Be(0);
    }

    [Fact]
    public async Task Renew_places_the_order_when_the_expiry_did_not_move()
    {
        _server.Enqueue(NameSiloOperations.GetDomainInfo, NameSiloFixtures.DomainInfo);
        _server.Enqueue(NameSiloOperations.RenewDomain, NameSiloFixtures.RenewSuccess);
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var context = new RegistrarRenewContext(
            NameSiloFixtures.Connection, NameSiloFixtures.HeldDomain, 1, new DateTimeOffset(2017, 1, 11, 0, 0, 0, TimeSpan.Zero));

        var result = await plugin.RenewAsync(context, CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        _server.Requests.Single(call => call.Operation == NameSiloOperations.RenewDomain).Parameter("years").Should().Be("1");
    }

    [Fact]
    public async Task GetTldPricing_reads_the_documented_price_list()
    {
        _server.Enqueue(NameSiloOperations.GetPrices, NameSiloFixtures.Prices);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.GetTldPricingAsync(new RegistrarPricingContext(NameSiloFixtures.Connection), CancellationToken.None);

        var com = result.Value!.Single(price => price.Tld == "com");
        com.Currency.Should().Be("USD");
        com.Register[1].Should().Be(10.00m);
        com.Transfer[1].Should().Be(10.40m);
        com.Renew[1].Should().Be(11.95m);
        result.Value.Should().HaveCount(2);
    }
}
