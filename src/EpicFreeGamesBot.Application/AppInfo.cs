using System.Diagnostics;
using System.Reflection;

namespace EpicFreeGamesBot.Application;

/// <summary>Версия приложения и время старта процесса — для «Статуса бота» (DESIGN.md §4.4).</summary>
public sealed class AppInfo
{
    /// <summary>Время старта процесса (UTC).</summary>
    public DateTime StartedAt { get; } = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    public string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(AppInfo).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";

        // «1.0.0+<sha коммита>» → «1.0.0+abcdef1»: полный хеш в панели не нужен.
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 && version.Length > plus + 8 ? version[..(plus + 8)] : version;
    }
}
