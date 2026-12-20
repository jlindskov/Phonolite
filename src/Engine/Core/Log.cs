using Brutal.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Phonolite.Core;

/// <summary>
/// Engine-wide logging. Replaces Crest's Log class and the CS_CORE_* / CS_* macros.
///   Crest:     CS_CORE_INFO("Window {0}x{1}", w, h);
///   Phonolite: Log.Core.Info($"Window {w}x{h}");
/// Logging is the one deliberate global in Phonolite: every system needs it, and it carries no state
/// that a test or a second engine instance would want to swap out.
/// </summary>
public static class Log
{
    /// <summary>Engine-internal messages (Crest: CS_CORE_*).</summary>
    public static readonly LogCategory Core = LogCategory.Make("Phonolite");

    /// <summary>Game / sandbox messages (Crest: CS_*).</summary>
    public static readonly LogCategory App = LogCategory.Make("App");

    // Categories made with LogCategory.Make before Initialize still work:
    // LogSystem.Initialize hooks up every category that already exists.
    public static void Initialize(LogLevel minimumLevel = LogLevel.Trace)
    {
        LogSystem.Initialize(builder =>
        {
            builder.SetMinimumLevel(minimumLevel);
            // Register our formatter, then tell the console logger to use it instead of the built-in "simple" one.
            builder.AddConsole(options => options.FormatterName = LogFormatter.Name);
            // Registered straight into the service container. AddConsoleFormatter<,>() would also work,
            // but it binds options from configuration via reflection, which NativeAOT warns about.
            builder.Services.AddSingleton<ConsoleFormatter, LogFormatter>();
        });
    }
}
