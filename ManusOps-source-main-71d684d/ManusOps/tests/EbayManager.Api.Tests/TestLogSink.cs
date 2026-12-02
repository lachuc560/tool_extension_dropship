using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace EbayManager.Api.Tests;

public class TestLogSink
{
    public ConcurrentBag<string> Messages { get; } = [];
}

public class TestLoggerProvider : ILoggerProvider
{
    private readonly TestLogSink _sink;

    public TestLoggerProvider(TestLogSink sink)
    {
        _sink = sink;
    }

    public ILogger CreateLogger(string categoryName) => new TestLogger(_sink, categoryName);

    public void Dispose()
    {
    }

    private sealed class TestLogger : ILogger
    {
        private readonly TestLogSink _sink;
        private readonly string _category;

        public TestLogger(TestLogSink sink, string category)
        {
            _sink = sink;
            _category = category;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (exception is not null)
            {
                text += $" {exception.GetType().Name}: {exception.Message}";
            }

            _sink.Messages.Add($"{_category}: {text}");
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose()
        {
        }
    }
}
