namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests that the ASP.NET Core error telemetry uses the names of the SharedKernel telemetry standard.</summary>
public sealed class AspNetCoreTelemetryNameTests
{
    [Fact]
    public void Meter_instruments_attributes_and_event_IDs_use_the_standard_names()
    {
        // Act, Assert
        AspNetCoreTelemetry.MeterName.ShouldBe("SharedKernel.AspNetCore");
        AspNetCoreTelemetry.UnhandledExceptionsCounterName.ShouldBe("sharedkernel.aspnetcore.unhandled_exceptions");
        AspNetCoreTelemetry.ErrorTypeTag.ShouldBe("error.type");
        AspNetCoreTelemetry.RouteTemplateTag.ShouldBe("http.route");
        AspNetCoreTelemetry.HandledTag.ShouldBe("sharedkernel.aspnetcore.handled");
        AspNetCoreTelemetry.UnhandledExceptionEventId.ShouldBe(4001);
    }
}
