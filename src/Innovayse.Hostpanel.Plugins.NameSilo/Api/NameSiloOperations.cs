namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>The NameSilo API operation names the plugin calls, exactly as the API reference spells them.</summary>
internal static class NameSiloOperations
{
    /// <summary>Checks whether names can be registered.</summary>
    public const string CheckRegisterAvailability = "checkRegisterAvailability";

    /// <summary>Registers a domain.</summary>
    public const string RegisterDomain = "registerDomain";

    /// <summary>Starts a transfer in.</summary>
    public const string TransferDomain = "transferDomain";

    /// <summary>Reads the last status of a transfer in.</summary>
    public const string CheckTransferStatus = "checkTransferStatus";

    /// <summary>Renews a domain.</summary>
    public const string RenewDomain = "renewDomain";

    /// <summary>Reads a domain of the account.</summary>
    public const string GetDomainInfo = "getDomainInfo";

    /// <summary>Reads the price list.</summary>
    public const string GetPrices = "getPrices";

    /// <summary>Reads the account balance; used to test the credentials.</summary>
    public const string GetAccountBalance = "getAccountBalance";

    /// <summary>
    /// Replaces the nameservers. The operation page could not be read when the plugin was written; the name and its
    /// <c>ns1</c>..<c>ns13</c> parameters follow <c>registerDomain</c> (see the operator docs).
    /// </summary>
    public const string ChangeNameServers = "changeNameServers";

    /// <summary>Locks a domain.</summary>
    public const string DomainLock = "domainLock";

    /// <summary>Unlocks a domain.</summary>
    public const string DomainUnlock = "domainUnlock";

    /// <summary>Turns automatic renewal on.</summary>
    public const string AddAutoRenewal = "addAutoRenewal";

    /// <summary>Turns automatic renewal off.</summary>
    public const string RemoveAutoRenewal = "removeAutoRenewal";

    /// <summary>Turns WHOIS privacy on.</summary>
    public const string AddPrivacy = "addPrivacy";

    /// <summary>Turns WHOIS privacy off.</summary>
    public const string RemovePrivacy = "removePrivacy";

    /// <summary>E-mails the authorization code to the administrative contact.</summary>
    public const string RetrieveAuthCode = "retrieveAuthCode";

    /// <summary>Reads contact profiles.</summary>
    public const string ContactList = "contactList";

    /// <summary>Creates a contact profile.</summary>
    public const string ContactAdd = "contactAdd";

    /// <summary>Assigns contact profiles to the roles of a domain.</summary>
    public const string ContactDomainAssociate = "contactDomainAssociate";

    /// <summary>Lists the DNS records of a domain.</summary>
    public const string DnsListRecords = "dnsListRecords";

    /// <summary>Adds a DNS record.</summary>
    public const string DnsAddRecord = "dnsAddRecord";

    /// <summary>Changes a DNS record.</summary>
    public const string DnsUpdateRecord = "dnsUpdateRecord";

    /// <summary>Deletes a DNS record.</summary>
    public const string DnsDeleteRecord = "dnsDeleteRecord";

    /// <summary>Lists the e-mail forwards of a domain.</summary>
    public const string ListEmailForwards = "listEmailForwards";

    /// <summary>Creates or changes an e-mail forward.</summary>
    public const string ConfigureEmailForward = "configureEmailForward";

    /// <summary>Deletes an e-mail forward.</summary>
    public const string DeleteEmailForward = "deleteEmailForward";

    /// <summary>Reads public WHOIS data of any domain.</summary>
    public const string WhoisInfo = "whoisInfo";
}
