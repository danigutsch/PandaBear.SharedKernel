using System.Globalization;

namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>
/// Named starting events for the generated integration event tests.
/// </summary>
internal static class SampleIntegrationEvents
{
    /// <summary>
    /// Creates the "Rio de Janeiro" tour event with a new id, occurring at 2026-07-05T12:30:00+00:00.
    /// </summary>
    public static TestIntegrationEvent RioCreated() => new(
        Guid.CreateVersion7(),
        DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture),
        "Rio de Janeiro");
}
