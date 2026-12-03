using Innovayse.Hostpanel.Plugins.NameSilo.Configuration;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>Where the live API is and how long a request may take.</summary>
/// <param name="LiveBaseAddress">The live API base address, absolute and ending in a slash.</param>
/// <param name="RequestTimeout">The deadline of one request, sending and reading together.</param>
internal sealed record NameSiloClientOptions(Uri LiveBaseAddress, TimeSpan RequestTimeout)
{
    /// <summary>Gets the options the host uses: the official live address and the default deadline.</summary>
    public static NameSiloClientOptions Default { get; } =
        new(new Uri(NameSiloDefaults.LiveBaseAddress, UriKind.Absolute), NameSiloDefaults.RequestTimeout);
}
