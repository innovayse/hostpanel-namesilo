using System.Net;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

/// <summary>A scripted reply of <see cref="StubHttpServer"/>.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The body.</param>
/// <param name="Delay">How long the server waits before it answers; used to make the plugin time out.</param>
public sealed record StubReply(HttpStatusCode Status, string Body, TimeSpan Delay)
{
    /// <summary>Builds a 200 JSON reply sent at once.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The reply.</returns>
    public static StubReply Json(string body)
    {
        return new StubReply(HttpStatusCode.OK, body, TimeSpan.Zero);
    }
}
