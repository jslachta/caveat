using Microsoft.Extensions.Logging;

namespace Caveat.Eval;

/// <summary>Writes log messages to the error output, so that they do not mix with the report. Used with --verbose.</summary>
public sealed class ConsoleLogger<T>(LogLevel minimum) : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= minimum;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            Console.Error.WriteLine($"  [{logLevel}] {formatter(state, exception)}{(exception is null ? string.Empty : " " + exception)}");
        }
    }
}
