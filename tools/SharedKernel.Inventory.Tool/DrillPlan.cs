using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>What a stop started at one moment would cost, and whether it may start.</summary>
/// <param name="StopAt">When the source stops.</param>
/// <param name="RestartAt">When it comes back.</param>
/// <param name="LatestStart">The last moment a stop still ends inside the window.</param>
/// <param name="WindowStart">When the window that holds the moment opens.</param>
/// <param name="WindowEnd">When it closes.</param>
/// <param name="Down">How long the source is down.</param>
/// <param name="Allowed">Whether the stop may start now.</param>
/// <param name="Reason">Why, with the arithmetic.</param>
internal sealed record DrillPlan(DateTime StopAt, DateTime RestartAt, DateTime LatestStart, DateTime WindowStart, DateTime WindowEnd, TimeSpan Down, bool Allowed, string Reason)
{
    /// <summary>Works out the plan of a stop at <paramref name="now"/>. A window that wraps past midnight is one interval, so today's and yesterday's are both tried.</summary>
    /// <param name="now">The local moment the stop would start.</param>
    /// <param name="drill">The declaration.</param>
    internal static DrillPlan Build(DateTime now, DrillDeclaration drill)
    {
        var down = drill.RequiredDown + drill.RestartMargin;
        var length = drill.WindowEnd - drill.WindowStart is { Ticks: > 0 } positive ? positive : drill.WindowEnd - drill.WindowStart + TimeSpan.FromDays(1);
        var today = now.Date + drill.WindowStart;
        var yesterday = today - TimeSpan.FromDays(1);

        // Yesterday's window always opened before now, so it holds the moment exactly when it has not closed yet; otherwise today's window is the one to judge.
        var opens = now < yesterday + length ? yesterday : today;
        var (closes, latest, restart) = (opens + length, opens + length - down, now + down);
        var window = $"{Format(drill.WindowStart)}-{Format(drill.WindowEnd)}";
        if (now < opens || now >= closes)
        {
            return new(now, restart, latest, opens, closes, down, false, $"{Clock(now)} is outside the {window} window, so the drill waits for it.");
        }

        return now > latest
            ? new(now, restart, latest, opens, closes, down, false, $"{Clock(now)} is inside the window but past the latest start of {Clock(latest)}: {Duration(down)} of down time from now brings the source back at {Clock(restart)}, after the window closes at {Format(drill.WindowEnd)}. A shorter drill cannot fire the alert, so this waits for tomorrow.")
            : new(now, restart, latest, opens, closes, down, true, $"stop at {Clock(now)}, back at {Clock(restart)}, {Duration(closes - restart)} before the window closes at {Format(drill.WindowEnd)}.");
    }

    /// <summary>Renders a duration as hours and minutes, such as <c>6h25m</c>.</summary>
    internal static string Duration(TimeSpan span)
        => string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}h{span.Minutes:00}m");

    /// <summary>Renders a moment as hours and minutes.</summary>
    internal static string Clock(DateTime moment) => moment.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Format(TimeSpan time) => time.ToString("hh\\:mm", CultureInfo.InvariantCulture);
}
