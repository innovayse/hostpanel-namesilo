using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Support;

/// <summary>
/// A real Kestrel server on a random loopback port, following the host repository's StubHttpServer fixture. Replies are
/// scripted per NameSilo operation and served in order; once an operation's queue is empty its last reply keeps being
/// served. An operation with no script answers 404, so an unexpected call makes the plugin fail loudly.
/// </summary>
public sealed class StubHttpServer : IAsyncDisposable
{
    /// <summary>The path every operation is served under, like the live <c>/api/</c>.</summary>
    private const string ApiPath = "api/";

    /// <summary>The running application.</summary>
    private readonly WebApplication _app;

    /// <summary>The replies still to serve, per operation.</summary>
    private readonly ConcurrentDictionary<string, ConcurrentQueue<StubReply>> _replies = new(StringComparer.Ordinal);

    /// <summary>The last reply served, per operation.</summary>
    private readonly ConcurrentDictionary<string, StubReply> _lastReplies = new(StringComparer.Ordinal);

    /// <summary>The requests received.</summary>
    private readonly ConcurrentQueue<RecordedCall> _requests = new();

    /// <summary>Whether the server was disposed.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="StubHttpServer"/> class.</summary>
    /// <param name="app">The started application.</param>
    /// <param name="baseAddress">The address it listens on.</param>
    private StubHttpServer(WebApplication app, Uri baseAddress)
    {
        _app = app;
        ApiBaseAddress = new Uri(baseAddress, ApiPath);
    }

    /// <summary>Gets the API base address, ending in <c>/api/</c>.</summary>
    public Uri ApiBaseAddress { get; }

    /// <summary>Gets the requests received so far, in order.</summary>
    public IReadOnlyList<RecordedCall> Requests => [.. _requests];

    /// <summary>Starts a server on a free loopback port.</summary>
    /// <returns>The running server.</returns>
    public static async Task<StubHttpServer> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        StubHttpServer? server = null;
        app.Run(context => server!.ServeAsync(context));
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        server = new StubHttpServer(app, new Uri(address.TrimEnd('/') + "/"));
        return server;
    }

    /// <summary>Queues a reply for an operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="reply">The reply.</param>
    public void Enqueue(string operation, StubReply reply)
    {
        _replies.GetOrAdd(operation, _ => new ConcurrentQueue<StubReply>()).Enqueue(reply);
    }

    /// <summary>Queues a 200 JSON reply for an operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="body">The body.</param>
    public void Enqueue(string operation, string body)
    {
        Enqueue(operation, StubReply.Json(body));
    }

    /// <summary>Counts the calls of one operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The number of calls.</returns>
    public int Calls(string operation)
    {
        return Requests.Count(call => call.Operation == operation);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    /// <summary>Records a request and writes the operation's next reply.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the reply is written.</returns>
    private async Task ServeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var operation = path[(path.LastIndexOf('/') + 1)..];
        _requests.Enqueue(new RecordedCall(context.Request.Method, operation, context.Request.QueryString.Value ?? string.Empty));

        if (_replies.TryGetValue(operation, out var queue) && queue.TryDequeue(out var next))
        {
            _lastReplies[operation] = next;
        }

        if (!_lastReplies.TryGetValue(operation, out var reply))
        {
            reply = new StubReply(HttpStatusCode.NotFound, string.Empty, TimeSpan.Zero);
        }

        if (reply.Delay > TimeSpan.Zero)
        {
            try
            {
                await Task.Delay(reply.Delay, context.RequestAborted);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }

        context.Response.StatusCode = (int)reply.Status;
        context.Response.ContentType = "application/json";
        await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(reply.Body));
    }
}
