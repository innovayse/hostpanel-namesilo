using Innovayse.Hostpanel.Plugins.NameSilo.Enums;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>
/// The NameSilo API answered, but not in a way the plugin can read, so the outcome of the call is unknown and the host
/// must retry. The message is fixed text: it never carries the request address (which holds the API key), the reply body
/// or an inner exception's message.
/// </summary>
internal sealed class NameSiloApiException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="NameSiloApiException"/> class.</summary>
    /// <param name="fault">What went wrong.</param>
    /// <param name="message">Fixed text that names no address, key or body.</param>
    public NameSiloApiException(NameSiloFault fault, string message)
        : base(message)
    {
        Fault = fault;
    }

    /// <summary>Gets what went wrong.</summary>
    public NameSiloFault Fault { get; }
}
