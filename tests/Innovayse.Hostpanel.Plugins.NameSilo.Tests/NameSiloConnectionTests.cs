using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Fakes;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests;

public sealed class NameSiloConnectionTests : IAsyncLifetime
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
    public async Task TestConnection_with_an_accepted_key_is_connected()
    {
        _server.Enqueue(NameSiloOperations.GetAccountBalance, NameSiloFixtures.Balance);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await RegistrarContract.AssertTestConnectionAnswersAsync(
            plugin, new RegistrarTestConnectionContext(NameSiloFixtures.Connection));

        result.Outcome.Should().Be(PanelConnectionOutcome.Connected);
        _server.Requests.Single().Parameter("key").Should().Be(NameSiloFixtures.ApiKey);
    }

    [Fact]
    public async Task TestConnection_with_a_rejected_key_is_an_authentication_failure()
    {
        _server.Enqueue(NameSiloOperations.GetAccountBalance, NameSiloFixtures.BalanceRejected);
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.TestConnectionAsync(new RegistrarTestConnectionContext(NameSiloFixtures.Connection), CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.AuthenticationFailed);
    }

    [Fact]
    public async Task TestConnection_that_times_out_is_unreachable_and_logs_no_key()
    {
        _server.Enqueue(NameSiloOperations.GetAccountBalance, new StubReply(System.Net.HttpStatusCode.OK, NameSiloFixtures.Balance, TimeSpan.FromSeconds(5)));
        var logger = new RecordingLogger();
        var plugin = NameSiloFixtures.CreatePlugin(_server, logger, TimeSpan.FromMilliseconds(300));

        var result = await plugin.TestConnectionAsync(new RegistrarTestConnectionContext(NameSiloFixtures.Connection), CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.Unreachable);
        logger.Lines.Should().NotContain(line => line.Contains(NameSiloFixtures.ApiKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TestConnection_without_a_key_is_not_configured_and_sends_nothing()
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);

        var result = await plugin.TestConnectionAsync(
            new RegistrarTestConnectionContext(NameSiloFixtures.Connection with { ApiKey = null }), CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.NotConfigured);
        _server.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://sandbox.example.test/api/")]
    [InlineData("https://user:pass@sandbox.example.test/api/")]
    public async Task Sandbox_mode_without_a_safe_https_address_never_calls_the_live_api(string? sandboxUrl)
    {
        var plugin = NameSiloFixtures.CreatePlugin(_server);
        var sandbox = NameSiloFixtures.Connection with { TestMode = true, ApiUrl = sandboxUrl };

        var test = await plugin.TestConnectionAsync(new RegistrarTestConnectionContext(sandbox), CancellationToken.None);
        var order = await plugin.RegisterAsync(NameSiloFixtures.Registration() with { Connection = sandbox }, CancellationToken.None);

        test.Outcome.Should().Be(PanelConnectionOutcome.NotConfigured);
        order.Outcome.Should().Be(PanelOperationOutcome.Refused);
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public void Connection_and_transfer_context_print_no_secret()
    {
        var transfer = new RegistrarTransferContext(NameSiloFixtures.Connection, NameSiloFixtures.Domain, "epp-secret-1", false, NameSiloFixtures.Contact);

        RegistrarContract.AssertHidesSecrets(NameSiloFixtures.Connection, NameSiloFixtures.ApiKey);
        RegistrarContract.AssertHidesSecrets(transfer, NameSiloFixtures.ApiKey, "epp-secret-1");
    }
}
