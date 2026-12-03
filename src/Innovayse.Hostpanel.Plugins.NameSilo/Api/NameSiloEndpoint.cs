using Hostpanel.Sdk.Plugins.Registrar;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>
/// Decides which API a connection talks to. The live API is fixed; the sandbox address is the one NameSilo hands out with
/// sandbox credentials, saved as the API address setting. In test mode the plugin never falls back to the live API: a
/// connection in test mode without a valid HTTPS sandbox address is not configured.
/// </summary>
internal static class NameSiloEndpoint
{
    /// <summary>Answers the base address of the API for a connection.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <param name="liveBaseAddress">The live API base address.</param>
    /// <returns>The base address ending in a slash, or <see langword="null"/> when the connection is not configured.</returns>
    public static Uri? Resolve(RegistrarConnection connection, Uri liveBaseAddress)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(liveBaseAddress);

        if (string.IsNullOrWhiteSpace(connection.ApiKey))
        {
            return null;
        }

        if (!connection.TestMode)
        {
            return liveBaseAddress;
        }

        return SandboxAddress(connection.ApiUrl);
    }

    /// <summary>Validates the saved sandbox address.</summary>
    /// <param name="apiUrl">The saved address.</param>
    /// <returns>The address with a trailing slash, or <see langword="null"/> when it is missing or unsafe.</returns>
    private static Uri? SandboxAddress(string? apiUrl)
    {
        if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out var address)
            || address.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(address.UserInfo)
            || !string.IsNullOrEmpty(address.Query)
            || !string.IsNullOrEmpty(address.Fragment))
        {
            return null;
        }

        return address.AbsoluteUri.EndsWith('/') ? address : new Uri(address.AbsoluteUri + "/", UriKind.Absolute);
    }
}
