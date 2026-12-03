namespace Innovayse.Hostpanel.Plugins.NameSilo.Enums;

/// <summary>Why a NameSilo reply could not be read, so the outcome of the call is unknown.</summary>
internal enum NameSiloFault
{
    /// <summary>The API answered with an HTTP status other than 2xx.</summary>
    UnexpectedStatus = 1,

    /// <summary>The body is not the documented JSON envelope with a numeric <c>reply.code</c>.</summary>
    MalformedReply = 2,
}
