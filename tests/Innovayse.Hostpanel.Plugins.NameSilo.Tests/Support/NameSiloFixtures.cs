using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Api;
using Innovayse.Hostpanel.Plugins.NameSilo.Tests.Fakes;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

/// <summary>
/// Reply bodies and contexts for the tests. Success bodies are the JSON samples of the NameSilo API reference
/// (namesilo.com/api-reference), with the domain the samples use. The reference documents no failure body, so the
/// failure bodies keep the documented envelope with a code that is not a documented success code; they are marked so.
/// </summary>
public static class NameSiloFixtures
{
    /// <summary>The domain of the documentation samples.</summary>
    public const string Domain = "namesilo.com";

    /// <summary>A recognisable fake API key, so a test can search for it in messages and logs.</summary>
    public const string ApiKey = "test-key-5f2c9d7e";

    /// <summary>The <c>getDomainInfo</c> sample.</summary>
    public const string DomainInfo = """
        {"request":{"operation":"getDomainInfo","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "created":"2009-01-11","expires":"2017-01-11","status":"Active","locked":"Yes","private":"Yes","auto_renew":"Yes",
        "traffic_type":"Forwarded","email_verification_required":"No","portfolio":"Main Portfolio",
        "forward_url":"https://www.namesilo.net","forward_type":"Temporary Forward (302)",
        "nameservers":[{"nameserver":"NS1.NAMESILO.COM","position":1},{"nameserver":"NS2.NAMESILO.COM","position":2}],
        "contact_ids":{"registrant":"444444","administrative":"555555","technical":"666666","billing":"7777777"}}}
        """;

    /// <summary>Not from the reference: a <c>getDomainInfo</c> failure for a domain the account does not hold.</summary>
    public const string DomainNotHeld = """
        {"request":{"operation":"getDomainInfo","ip":"55.555.55.55"},"reply":{"code":200,"detail":"Domain is not active, or does not belong to this user"}}
        """;

    /// <summary>The <c>registerDomain</c> sample.</summary>
    public const string RegisterSuccess = """
        {"request":{"operation":"registerDomain","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "message":"Your domain registration was successfully processed.","domain":"namesilo.com","order_amount":7.77}}
        """;

    /// <summary>Not from the reference: a <c>registerDomain</c> refusal with an undocumented code.</summary>
    public const string RegisterRefused = """
        {"request":{"operation":"registerDomain","ip":"55.555.55.55"},"reply":{"code":261,"detail":"Invalid domain"}}
        """;

    /// <summary>The <c>checkRegisterAvailability</c> sample.</summary>
    public const string Availability = """
        {"request":{"operation":"checkRegisterAvailability","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "available":[{"domain":"namesilo.com","price":9.99,"premium":0,"duration":1}],
        "unavailable":{"domain":"namesilo.net"},"invalid":{"domain":"n#mesilo.com"}}}
        """;

    /// <summary>The <c>checkRegisterAvailability</c> sample shape, with the test domain in the unavailable list.</summary>
    public const string Unavailable = """
        {"request":{"operation":"checkRegisterAvailability","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "unavailable":{"domain":"namesilo.com"}}}
        """;

    /// <summary>The <c>renewDomain</c> sample.</summary>
    public const string RenewSuccess = """
        {"request":{"operation":"renewDomain","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "message":"Your domain renewal was successfully processed.","domain":"namesilo.com","order_amount":7.77}}
        """;

    /// <summary>The <c>transferDomain</c> sample.</summary>
    public const string TransferSuccess = """
        {"request":{"operation":"transferDomain","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "message":"Your domain transfer was successfully processed.","domain":"namesilo.com","order_amount":"7.77"}}
        """;

    /// <summary>Not from the reference: <c>checkTransferStatus</c> for a domain with no transfer.</summary>
    public const string NoTransfer = """
        {"request":{"operation":"checkTransferStatus","ip":"55.555.55.55"},"reply":{"code":200,"detail":"No transfer found"}}
        """;

    /// <summary>The <c>domainLock</c> sample: already locked.</summary>
    public const string AlreadyLocked = """
        {"request":{"operation":"domainLock","ip":"55.555.55.55"},"reply":{"code":252,"detail":"Domain is already Locked - No update made."}}
        """;

    /// <summary>The <c>getPrices</c> sample.</summary>
    public const string Prices = """
        {"request":{"operation":"getPrices","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "com":{"registration":10.00,"transfer":10.40,"renew":11.95},"net":{"registration":11.85,"transfer":11.35,"renew":11.85}}}
        """;

    /// <summary>The <c>dnsListRecords</c> sample, with the commas the published sample misses.</summary>
    public const string DnsRecords = """
        {"request":{"operation":"dnsListRecords","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success",
        "resource_record":[
        {"record_id":"1a2b3c4d5e6f","type":"A","host":"test.namesilo.com","value":"55.555.55.55","ttl":"7207","distance":"0"},
        {"record_id":"1a2b3c4d5e6g","type":"A","host":"namesilo.com","value":"192.0.2.10","ttl":"7207","distance":"0"},
        {"record_id":"1a2b3c4d5e6h","type":"MX","host":"namesilo.com","value":"mx1.namesilo.com","ttl":"7207","distance":"10"}]}}
        """;

    /// <summary>The <c>getAccountBalance</c> sample.</summary>
    public const string Balance = """
        {"request":{"operation":"getAccountBalance","ip":"55.555.55.55"},"reply":{"code":300,"detail":"success","balance":355.75}}
        """;

    /// <summary>Not from the reference: <c>getAccountBalance</c> with a rejected key.</summary>
    public const string BalanceRejected = """
        {"request":{"operation":"getAccountBalance","ip":"55.555.55.55"},"reply":{"code":110,"detail":"Invalid API Key"}}
        """;

    /// <summary>A live connection with the fake key.</summary>
    public static RegistrarConnection Connection { get; } = new(null, ApiKey, null, null, false);

    /// <summary>The domain of the samples, as the host holds it.</summary>
    public static RegistrarDomain HeldDomain { get; } = new(Domain, Domain);

    /// <summary>A contact that passes the documented limits.</summary>
    public static RegistrarContact Contact { get; } = new(
        "Homer",
        "Simpson",
        null,
        "homer@example.test",
        "+1.4805555555",
        "742 Evergreen Terrace",
        null,
        "Springfield",
        "OR",
        "97403",
        "US");

    /// <summary>Builds the plugin against the stub, as the host would build it against the live API.</summary>
    /// <param name="server">The stub; its address stands in for the live API.</param>
    /// <param name="logger">The log, or a fresh one.</param>
    /// <param name="timeout">The request deadline, or 10 seconds.</param>
    /// <returns>The plugin.</returns>
    public static NameSiloRegistrarPlugin CreatePlugin(StubHttpServer server, RecordingLogger? logger = null, TimeSpan? timeout = null)
    {
        return new NameSiloRegistrarPlugin(
            new ConfigurationBuilder().Build(),
            logger ?? new RecordingLogger(),
            new StubPanelTransport(),
            TimeProvider.System,
            new NameSiloClientOptions(server.ApiBaseAddress, timeout ?? TimeSpan.FromSeconds(10)));
    }

    /// <summary>Builds a registration of the sample domain.</summary>
    /// <returns>The context.</returns>
    public static RegistrarRegisterContext Registration()
    {
        return new RegistrarRegisterContext(Connection, Domain, 2, true, true, ["ns1.example.test", "ns2.example.test"], Contact);
    }
}
