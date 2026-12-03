namespace Innovayse.Hostpanel.Plugins.NameSilo.Configuration;

/// <summary>Fixed values of the NameSilo API that the plugin does not let an operator change.</summary>
internal static class NameSiloDefaults
{
    /// <summary>The plugin id, as <c>plugin.json</c> declares it.</summary>
    public const string PluginId = "namesilo";

    /// <summary>The live API base address. Every operation is <c>{base}{operation}</c>.</summary>
    public const string LiveBaseAddress = "https://www.namesilo.com/api/";

    /// <summary>The API version the plugin speaks (the documented current version).</summary>
    public const string ApiVersion = "1";

    /// <summary>The response format the plugin asks for.</summary>
    public const string ResponseType = "json";

    /// <summary>
    /// The currency NameSilo prices are quoted in. Not stated on the operation pages; NameSilo bills in US dollars.
    /// </summary>
    public const string PriceCurrency = "USD";

    /// <summary>How long one request may take before it is given up as timed out.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The largest reply body the plugin reads; the price list is the largest documented reply.</summary>
    public const int MaxReplyBytes = 4 * 1024 * 1024;
}
