namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Tests that the authentication-event telemetry uses the names of the SharedKernel telemetry standard.</summary>
public sealed class AuthenticationTelemetryNameTests
{
    [Fact]
    public void Meter_instruments_attributes_and_event_IDs_use_the_standard_names()
    {
        // Act, Assert
        AuthenticationTelemetry.MeterName.ShouldBe("SharedKernel.AspNetCore.Authentication");
        AuthenticationTelemetry.EventsCounterName.ShouldBe("sharedkernel.aspnetcore.authentication.events");
        AuthenticationTelemetry.EventTag.ShouldBe("sharedkernel.aspnetcore.authentication.event");
        AuthenticationTelemetry.ReasonTag.ShouldBe("sharedkernel.aspnetcore.authentication.reason");
        AuthenticationTelemetry.SchemeTag.ShouldBe("sharedkernel.aspnetcore.authentication.scheme");
        AuthenticationTelemetry.AuthenticationEventId.ShouldBe(4501);
    }
}
