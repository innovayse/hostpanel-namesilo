namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>
/// The <c>reply.code</c> values the NameSilo operation pages document. Every other code is a failure whose meaning the
/// plugin does not guess: it logs the number and decides from what it can read back from the account.
/// </summary>
internal static class NameSiloReplyCodes
{
    /// <summary>The operation succeeded.</summary>
    public const int Success = 300;

    /// <summary><c>registerDomain</c>/<c>transferDomain</c>: done, but the default nameservers were used.</summary>
    public const int DoneWithDefaultNameservers = 301;

    /// <summary><c>registerDomain</c>/<c>transferDomain</c>: done, but the account's default contact profile was used.</summary>
    public const int DoneWithDefaultContact = 302;

    /// <summary><c>addAutoRenewal</c>: the domain already renews automatically; nothing changed.</summary>
    public const int AutoRenewAlreadyOn = 250;

    /// <summary><c>removeAutoRenewal</c>: the domain already does not renew automatically; nothing changed.</summary>
    public const int AutoRenewAlreadyOff = 251;

    /// <summary><c>domainLock</c>: the domain is already locked; nothing changed.</summary>
    public const int AlreadyLocked = 252;

    /// <summary><c>domainUnlock</c>: the domain is already unlocked; nothing changed.</summary>
    public const int AlreadyUnlocked = 253;

    /// <summary>Tells whether a registration or transfer order was placed, possibly with account defaults.</summary>
    /// <param name="code">The reply code.</param>
    /// <returns><see langword="true"/> for 300, 301 and 302.</returns>
    public static bool IsOrderPlaced(int code)
    {
        return code is Success or DoneWithDefaultNameservers or DoneWithDefaultContact;
    }
}
