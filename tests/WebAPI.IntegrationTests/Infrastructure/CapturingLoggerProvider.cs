using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Bellek içi log yakalayıcı: her kategori, her düzey. Satır = düzey + kategori + biçimlenmiş mesaj +
/// varsa istisnanın tam metni (iç istisnalar dahil). Spec 0005, Risk R6.
/// </summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public IReadOnlyList<string> Messages => [.. _messages];

    public ILogger CreateLogger(string categoryName) =>
        new CapturingLogger(categoryName, _messages);

    public void Dispose() { }

    private sealed class CapturingLogger(string category, ConcurrentQueue<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            var line = $"{logLevel} {category}[{eventId.Id}]: {formatter(state, exception)}";
            sink.Enqueue(exception is null ? line : line + Environment.NewLine + exception);
        }
    }
}
