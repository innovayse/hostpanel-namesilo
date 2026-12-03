using Microsoft.AspNetCore.WebUtilities;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

/// <summary>A request <see cref="StubHttpServer"/> received.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Operation">The NameSilo operation: the last segment of the path.</param>
/// <param name="QueryString">The raw query string, starting with <c>?</c>.</param>
public sealed record RecordedCall(string Method, string Operation, string QueryString)
{
    /// <summary>Reads one decoded query parameter.</summary>
    /// <param name="name">The parameter name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Parameter(string name)
    {
        return QueryHelpers.ParseQuery(QueryString).TryGetValue(name, out var values) ? values.ToString() : null;
    }
}
