using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.NameSilo.Configuration;
using Innovayse.Hostpanel.Plugins.NameSilo.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Api;

/// <summary>
/// Sends one NameSilo API operation and reads its <c>reply</c>. The API takes the key in the query string, so the request
/// address is a secret: it is never logged, never put in an exception message, and every transport failure surfaces as a
/// <see cref="PluginHttpException"/> or <see cref="NameSiloApiException"/> with fixed text.
/// </summary>
internal sealed class NameSiloClient
{
    /// <summary>The query parameter that names the API version.</summary>
    private const string VersionParameter = "version";

    /// <summary>The query parameter that names the response format.</summary>
    private const string TypeParameter = "type";

    /// <summary>The query parameter that carries the API key.</summary>
    private const string KeyParameter = "key";

    /// <summary>The top level member of every reply.</summary>
    private const string ReplyMember = "reply";

    /// <summary>The member of <c>reply</c> that holds the result code.</summary>
    private const string CodeMember = "code";

    /// <summary>The host's transport; the only way the plugin reaches the network.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>Sends with a deadline and reads with a size limit.</summary>
    private readonly PluginHttp _http;

    /// <summary>The live address and the deadline.</summary>
    private readonly NameSiloClientOptions _options;

    /// <summary>The plugin's log.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NameSiloClient"/> class.</summary>
    /// <param name="transport">The host's transport.</param>
    /// <param name="http">The deadline and size guard.</param>
    /// <param name="options">The live address and the deadline.</param>
    /// <param name="logger">The plugin's log.</param>
    public NameSiloClient(IPanelTransport transport, PluginHttp http, NameSiloClientOptions options, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _transport = transport;
        _http = http;
        _options = options;
        _logger = logger;
    }

    /// <summary>Tells whether a connection has an API key and, in test mode, a usable sandbox address.</summary>
    /// <param name="connection">The saved connection.</param>
    /// <returns><see langword="true"/> when calls can be sent.</returns>
    public bool IsConfigured(RegistrarConnection connection)
    {
        return NameSiloEndpoint.Resolve(connection, _options.LiveBaseAddress) is not null;
    }

    /// <summary>Sends one operation with a GET request, as the API requires, and reads its reply.</summary>
    /// <param name="connection">The saved connection; must be configured.</param>
    /// <param name="operation">The operation name, one of <see cref="NameSiloOperations"/>.</param>
    /// <param name="parameters">The operation's parameters, unencoded.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reply.</returns>
    /// <exception cref="InvalidOperationException">The connection is not configured.</exception>
    /// <exception cref="PluginHttpException">The API could not be reached or did not answer in time.</exception>
    /// <exception cref="NameSiloApiException">The API answered with something other than the documented envelope.</exception>
    public async Task<NameSiloReply> SendAsync(
        RegistrarConnection connection,
        string operation,
        IReadOnlyList<KeyValuePair<string, string>> parameters,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(parameters);

        var baseAddress = NameSiloEndpoint.Resolve(connection, _options.LiveBaseAddress)
            ?? throw new InvalidOperationException("The NameSilo connection is not configured.");
        var address = BuildAddress(baseAddress, operation, connection.ApiKey ?? string.Empty, parameters);

        var client = _transport.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        using var response = await _http.SendAsync(client, request, _options.RequestTimeout, ct);
        PluginHttp.EnsureFinalHost(response, address);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("NameSilo {Operation} answered HTTP status {Status}", operation, (int)response.StatusCode);
            throw new NameSiloApiException(NameSiloFault.UnexpectedStatus, "The NameSilo API answered with an unexpected HTTP status.");
        }

        var body = await _http.ReadBoundedAsync(response, NameSiloDefaults.MaxReplyBytes, _options.RequestTimeout, ct);
        var reply = Parse(body);
        _logger.LogDebug("NameSilo {Operation} answered code {Code}", operation, reply.Code);

        return reply;
    }

    /// <summary>Builds the request address: base, operation, the fixed arguments, the key and the operation's parameters.</summary>
    /// <param name="baseAddress">The API base address ending in a slash.</param>
    /// <param name="operation">The operation name.</param>
    /// <param name="apiKey">The API key.</param>
    /// <param name="parameters">The operation's parameters.</param>
    /// <returns>The absolute address. It holds the key: never log it.</returns>
    private static Uri BuildAddress(
        Uri baseAddress,
        string operation,
        string apiKey,
        IReadOnlyList<KeyValuePair<string, string>> parameters)
    {
        var query = new StringBuilder();
        Append(query, VersionParameter, NameSiloDefaults.ApiVersion);
        Append(query, TypeParameter, NameSiloDefaults.ResponseType);
        Append(query, KeyParameter, apiKey);
        foreach (var (name, value) in parameters)
        {
            Append(query, name, value);
        }

        return new Uri(baseAddress, Uri.EscapeDataString(operation) + "?" + query);
    }

    /// <summary>Appends one encoded <c>name=value</c> pair.</summary>
    /// <param name="query">The query being built.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The unencoded value.</param>
    private static void Append(StringBuilder query, string name, string value)
    {
        if (query.Length > 0)
        {
            query.Append('&');
        }

        query.Append(Uri.EscapeDataString(name)).Append('=').Append(Uri.EscapeDataString(value));
    }

    /// <summary>Reads the <c>reply</c> object and its numeric code.</summary>
    /// <param name="body">The reply body.</param>
    /// <returns>The reply, detached from the document.</returns>
    /// <exception cref="NameSiloApiException">The body is not the documented envelope.</exception>
    private static NameSiloReply Parse(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(ReplyMember, out var reply)
                && NameSiloJson.Integer(reply, CodeMember) is { } code)
            {
                return new NameSiloReply(code, reply.Clone());
            }
        }
        catch (JsonException)
        {
            // Not rethrown as the inner exception: a parser message can quote part of the body.
        }

        throw new NameSiloApiException(NameSiloFault.MalformedReply, "The NameSilo API answered with a body that is not a NameSilo reply.");
    }
}
