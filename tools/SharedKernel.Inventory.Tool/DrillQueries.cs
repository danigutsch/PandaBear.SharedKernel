namespace SharedKernel.Inventory.Tool;

/// <summary>The questions a drill report asks of the metrics store, each over the same lookback.</summary>
/// <param name="Fired">Whether the drilled alert reached <c>firing</c> at any time in the window.</param>
/// <param name="Anything">Every alert that fired in the window, by name and severity. It is deliberately not scoped to the drilled alert: a stop that also raises another alert is what the drill is run to find.</param>
/// <param name="Sent">The notifications the integration sent in the window, or <see langword="null"/> when none is declared.</param>
/// <param name="Failed">The notifications the integration failed to send in the window, or <see langword="null"/> when none is declared.</param>
internal sealed record DrillQueries(string Fired, string Anything, string? Sent, string? Failed)
{
    /// <summary>Builds the questions. <c>max_over_time</c> rather than an instant read, because by the morning the alert has resolved and an instant query would answer about now.</summary>
    /// <param name="drill">The declaration.</param>
    /// <param name="window">The lookback, such as <c>12h</c>.</param>
    internal static DrillQueries For(DrillDeclaration drill, string window) => new(
        $"max_over_time(ALERTS{{alertname=\"{drill.Alert}\",alertstate=\"firing\"}}[{window}])",
        $"count by (alertname, severity) (max_over_time(ALERTS{{alertstate=\"firing\"}}[{window}]))",
        drill.Integration is null ? null : $"sum(increase(alertmanager_notifications_total{{integration=\"{drill.Integration}\"}}[{window}]))",
        drill.Integration is null ? null : $"sum(increase(alertmanager_notifications_failed_total{{integration=\"{drill.Integration}\"}}[{window}]))");

    /// <summary>Checks a lookback such as <c>12h</c>, so that it can sit inside a query bracket.</summary>
    /// <param name="window">The text.</param>
    internal static bool ValidWindow(string window)
        => window.Length is >= 2 and <= 5 && window[^1] is 's' or 'm' or 'h' or 'd' or 'w' && window[0] is >= '1' and <= '9' && window[..^1].All(char.IsAsciiDigit);
}
