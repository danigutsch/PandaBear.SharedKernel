using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>What an alert drill needs to know about one site: the alert that is drilled, the daily window in which its source may be down, and how long it must stay down.</summary>
/// <param name="Alert">The name of the alert that the drill expects to fire.</param>
/// <param name="WindowStart">The minute of the day at which the window opens.</param>
/// <param name="WindowEnd">The minute of the day at which the window closes; an earlier minute than the start means that it closes the next day.</param>
/// <param name="RequiredDown">How long the source must stay down for the alert to fire: its own staleness plus its <c>for:</c> clause.</param>
/// <param name="RestartMargin">The time past <paramref name="RequiredDown"/> before the source is restarted, so the restart is after the <c>for:</c> clause.</param>
/// <param name="RestartUnit">The name of the timer that restarts the source, or <see langword="null"/>.</param>
/// <param name="MetricsUrl">The origin of the metrics store the report reads, or <see langword="null"/> when the declaration only plans.</param>
/// <param name="Integration">The notification integration whose sent and failed notifications the report counts, or <see langword="null"/> to leave them out.</param>
internal sealed record DrillDeclaration(string Alert, TimeSpan WindowStart, TimeSpan WindowEnd, TimeSpan RequiredDown, TimeSpan RestartMargin, string? RestartUnit, Uri? MetricsUrl, string? Integration)
{
    private const int MaximumSeconds = 7 * 24 * 3600;

    /// <summary>Reads and validates the whole declaration before anything is asked of a store.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    public static async Task<DrillDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await DeclarationFile.Read(path, ["alert", "window", "requiredDownSeconds", "restartMarginSeconds"], ["restartUnit", "metricsUrl", "notificationIntegration"], ct).ConfigureAwait(false);
        var window = Fields(root["window"], "start", "end");
        var required = Count(root["requiredDownSeconds"], MaximumSeconds);
        var url = root.TryGetValue("metricsUrl", out var origin) ? Url(origin) : null;
        if (required == 0)
        {
            throw new FormatException("requiredDownSeconds must be positive.");
        }

        return new(Name(root["alert"], "alert"), Clock(window["start"]), Clock(window["end"]), TimeSpan.FromSeconds(required), TimeSpan.FromSeconds(Count(root["restartMarginSeconds"], MaximumSeconds)),
            root.TryGetValue("restartUnit", out var unit) ? SmokeDeclaration.Identifier(unit, "restartUnit") : null, url,
            root.TryGetValue("notificationIntegration", out var integration) ? Name(integration, "notificationIntegration") : null);
    }

    private static string Name(YamlValue value, string what)
        => Text(value) is { Length: <= 128 } text && (char.IsAsciiLetter(text[0]) || text[0] == '_') && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')
            ? text : throw new FormatException($"{what} is a name of letters, digits, '_', '-' and '.'.");

    private static TimeSpan Clock(YamlValue value)
        => TimeSpan.TryParseExact(Text(value), "hh\\:mm", CultureInfo.InvariantCulture, out var time) ? time : throw new FormatException("A window time is HH:MM, from 00:00 to 23:59.");

    /// <summary>Reads the origin of a metrics store.</summary>
    /// <param name="value">The declared value.</param>
    /// <exception cref="FormatException">The value is not an http or https URL without credentials, query or fragment.</exception>
    public static Uri Url(YamlValue value)
        => Uri.TryCreate(Text(value), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && url.Host.Length > 0 && url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0
            ? url : throw new FormatException("metricsUrl must be an http or https URL without credentials, query or fragment.");
}
