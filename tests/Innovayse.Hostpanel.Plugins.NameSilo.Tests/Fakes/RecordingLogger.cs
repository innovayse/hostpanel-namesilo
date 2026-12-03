using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.NameSilo.Tests.Fakes;

/// <summary>A logger that keeps every formatted line, so a test can show that no secret reaches the log.</summary>
public sealed class RecordingLogger : ILogger
{
    /// <summary>The formatted lines, with any exception text.</summary>
    private readonly ConcurrentQueue<string> _lines = new();

    /// <summary>Gets the lines written so far.</summary>
    public IReadOnlyList<string> Lines => [.. _lines];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _lines.Enqueue(formatter(state, exception) + (exception is null ? string.Empty : " " + exception));
    }
}
