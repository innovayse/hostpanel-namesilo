using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Fakes;

/// <summary>Gives out clients that, like the host's, never follow redirects.</summary>
public sealed class StubPanelTransport : IPanelTransport
{
    /// <inheritdoc />
    public HttpClient CreateClient()
    {
        return new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
    }
}
