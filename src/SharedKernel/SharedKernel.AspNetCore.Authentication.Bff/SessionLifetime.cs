using System.Globalization;
using Microsoft.AspNetCore.Authentication;

namespace SharedKernel.AspNetCore.Authentication.Bff;

/// <summary>
/// Records when a session's first ticket was stored and bounds every later ticket of the session by the absolute lifetime
/// counted from then.
/// </summary>
internal static class SessionLifetime
{
    // Persisted in stored tickets; renaming it would end the absolute lifetime of every existing session.
    private const string StartedItem = ".sharedkernel.bff.session-started";

    /// <summary>Marks the ticket as the start of a session at <paramref name="now"/>.</summary>
    /// <param name="ticket">The ticket of the session's first store.</param>
    /// <param name="now">The current time.</param>
    internal static void Start(AuthenticationTicket ticket, DateTimeOffset now) =>
        ticket.Properties.Items[StartedItem] = now.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the earlier of the ticket's own expiry and the end of the absolute lifetime counted from the session's start,
    /// or from the ticket's issue time, or <paramref name="now"/>, when the start was not recorded.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="absoluteLifetime">The longest a session may last.</param>
    /// <param name="now">The current time.</param>
    internal static DateTimeOffset Expiry(AuthenticationTicket ticket, TimeSpan absoluteLifetime, DateTimeOffset now)
    {
        var started = ticket.Properties.Items.TryGetValue(StartedItem, out var value)
            && DateTimeOffset.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : ticket.Properties.IssuedUtc ?? now;
        var absoluteEnd = started.Add(absoluteLifetime);
        return ticket.Properties.ExpiresUtc is { } expiresUtc && expiresUtc < absoluteEnd ? expiresUtc : absoluteEnd;
    }
}
