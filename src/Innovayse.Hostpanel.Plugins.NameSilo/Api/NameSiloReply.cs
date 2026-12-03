using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>The <c>reply</c> object of a NameSilo answer.</summary>
/// <param name="Code">The <c>reply.code</c> value.</param>
/// <param name="Body">The whole <c>reply</c> object, detached from the parsed document.</param>
internal sealed record NameSiloReply(int Code, JsonElement Body)
{
    /// <summary>Gets a value indicating whether the code is <see cref="NameSiloReplyCodes.Success"/>.</summary>
    public bool IsSuccess => Code == NameSiloReplyCodes.Success;
}
