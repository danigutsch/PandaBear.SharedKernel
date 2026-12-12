namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Tests that the rate-limiting telemetry uses the names of the SharedKernel telemetry standard.</summary>
public sealed class RateLimitingTelemetryNameTests
{
    [Fact]
    public void Meter_instruments_attributes_and_event_IDs_use_the_standard_names()
    {
        // Act, Assert
        RateLimitingTelemetry.MeterName.ShouldBe("SharedKernel.AspNetCore.RateLimiting");
        RateLimitingTelemetry.RejectionsCounterName.ShouldBe("sharedkernel.aspnetcore.rate_limit.rejections");
        RateLimitingTelemetry.PolicyTag.ShouldBe("sharedkernel.aspnetcore.rate_limit.policy");
        RateLimitingTelemetry.NoPolicy.ShouldBe("none");
        RateLimitingTelemetry.RejectionEventId.ShouldBe(4404);
    }
}
