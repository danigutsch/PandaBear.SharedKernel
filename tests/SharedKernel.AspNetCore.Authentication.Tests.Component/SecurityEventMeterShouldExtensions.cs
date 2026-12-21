namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Names the expectations the authentication tests state about the recorded event counter.</summary>
internal static class SecurityEventMeterShouldExtensions
{
    /// <summary>Asserts that exactly one measurement was recorded, with the given event and reason tags.</summary>
    /// <param name="meters">The collector of the authentication meters.</param>
    /// <param name="eventName">The expected event tag.</param>
    /// <param name="reason">The expected reason tag.</param>
    /// <returns>The measurement, for further checks.</returns>
    public static RecordedMeasurement ShouldHaveReported(this MeterCollector meters, string eventName, string reason)
    {
        var measurement = meters.Measurements.ShouldHaveSingleItem();
        measurement.Tags[AuthenticationTelemetry.EventTag].ShouldBe(eventName);
        measurement.Tags[AuthenticationTelemetry.ReasonTag].ShouldBe(reason);
        return measurement;
    }
}
