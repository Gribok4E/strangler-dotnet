using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Strangler.IntegrationTests.Fixtures;

public sealed record LogLine(LogLevel Level, string Category, string Message, bool HasException = false);

/// <summary>Keeps every log line of a host so a test can assert on it.</summary>
public sealed class LogCollector : ILoggerProvider
{
    private readonly ConcurrentQueue<LogLine> _lines = new();

    public IReadOnlyList<LogLine> Lines => [.. _lines];

    public ILogger CreateLogger(string categoryName)
    {
        return new Collector(categoryName, _lines);
    }

    public void Dispose()
    {
    }

    private sealed class Collector(string category, ConcurrentQueue<LogLine> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lines.Enqueue(new LogLine(logLevel, category, formatter(state, exception), exception is not null));
        }
    }
}
