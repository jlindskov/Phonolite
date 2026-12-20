using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace Phonolite.Core;

/// <summary>
/// Formats one log line as:  18:54:03.832 [Info    ] Phonolite: message
/// The console logger calls Write for every message that passes the level filter,
/// and prints whatever we write into the TextWriter.
/// </summary>
internal sealed class LogFormatter() : ConsoleFormatter(Name)
{
    public new const string Name = "phonolite";

    // ANSI escape codes: the terminal reads these as "switch colour" instead of printing them.
    private const string Reset = "\e[0m";
    private const string Grey = "\e[90m";

    public override void Write<TState>(
        in LogEntry<TState> logEntry,
        IExternalScopeProvider? scopeProvider,
        TextWriter textWriter)
    {
        string message = logEntry.Formatter(logEntry.State, logEntry.Exception);
        if (string.IsNullOrEmpty(message) && logEntry.Exception is null)
            return;

        // A switch expression: like a C++ switch, but it returns a value.
        // The parentheses make a tuple, so one switch gives back two values.
        (string label, string colour) = logEntry.LogLevel switch
        {
            LogLevel.Trace       => ("Trace", "\e[90m"),   // grey
            LogLevel.Debug       => ("Debug", "\e[36m"),   // cyan
            LogLevel.Information => ("Info", "\e[32m"),    // green
            LogLevel.Warning     => ("Warning", "\e[33m"), // yellow
            LogLevel.Error       => ("Error", "\e[31m"),   // red
            LogLevel.Critical    => ("Critical", "\e[1;37;41m"), // bold white on red
            _                    => ("None", Reset),
        };

        textWriter.Write(Grey);
        textWriter.Write(DateTime.Now.ToString("HH:mm:ss.fff "));
        textWriter.Write(colour);
        textWriter.Write($"[{label,-8}]"); // ",-8" = left-align, pad to 8 characters
        textWriter.Write(Reset);
        textWriter.Write($" {logEntry.Category}: ");
        textWriter.WriteLine(message);

        if (logEntry.Exception is not null)
            textWriter.WriteLine(logEntry.Exception.ToString());
    }
}
