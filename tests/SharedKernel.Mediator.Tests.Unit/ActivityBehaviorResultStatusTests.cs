using System.Diagnostics;
using SharedKernel.Results;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Tests that the activity behavior records the status of a returned result next to the dispatch outcome.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ContractsCapability)]
[Collection(MediatorActivityGroup.Name)]
public sealed class ActivityBehaviorResultStatusTests
{
    [Fact]
    public void The_result_status_tag_has_a_stable_name()
    {
        // Act
        var name = MediatorTelemetry.TagResultStatus;

        // Assert
        name.ShouldBe("sharedkernel.mediator.result.status");
    }

    [Fact]
    public async Task A_failed_result_is_tagged_with_its_status_while_the_dispatch_still_succeeds()
    {
        // Arrange
        List<Activity> stoppedActivities = [];
        using var listener = ActivityBehaviorTestsHelpers.CreateCapturingListener(stoppedActivities);
        var behavior = new ActivityBehavior<ActivityResultTestTypes.Archive, Result>();

        // Act
        var result = await behavior.Handle(
            new ActivityResultTestTypes.Archive(),
            static () => ValueTask.FromResult(Result.NotFound("The tour does not exist.")),
            CancellationToken.None);

        // Assert
        result.Status.ShouldBe(ResultStatus.NotFound);
        var activity = stoppedActivities.ShouldHaveSingleItem();
        activity.GetTagItem(MediatorTelemetry.TagResultStatus).ShouldBe("not_found");
        activity.GetTagItem(MediatorTelemetry.TagOutcome).ShouldBe(MediatorTelemetry.OutcomeSuccess);
        activity.Status.ShouldBe(ActivityStatusCode.Ok);
    }

    [Fact]
    public async Task A_successful_valued_result_is_tagged_with_its_status()
    {
        // Arrange
        List<Activity> stoppedActivities = [];
        using var listener = ActivityBehaviorTestsHelpers.CreateCapturingListener(stoppedActivities);
        var behavior = new ActivityResultTestTypes.ModuleActivityBehavior<ActivityResultTestTypes.Load, Result<string>>();

        // Act
        var result = await behavior.Handle(
            new ActivityResultTestTypes.Load(),
            static () => ValueTask.FromResult(Result.Created("tour")),
            CancellationToken.None);

        // Assert
        result.Value.ShouldBe("tour");
        stoppedActivities.ShouldHaveSingleItem().GetTagItem(MediatorTelemetry.TagResultStatus).ShouldBe("created");
    }

    [Theory]
    [InlineData(ResultStatus.Ok, "ok")]
    [InlineData(ResultStatus.Accepted, "accepted")]
    [InlineData(ResultStatus.NoContent, "no_content")]
    [InlineData(ResultStatus.Invalid, "invalid")]
    [InlineData(ResultStatus.Unauthorized, "unauthorized")]
    [InlineData(ResultStatus.Forbidden, "forbidden")]
    [InlineData(ResultStatus.NotFound, "not_found")]
    [InlineData(ResultStatus.Conflict, "conflict")]
    [InlineData(ResultStatus.Error, "error")]
    [InlineData(ResultStatus.CriticalError, "critical_error")]
    [InlineData(ResultStatus.Unavailable, "unavailable")]
    public async Task Every_status_has_a_snake_case_tag_value(ResultStatus status, string expected)
    {
        // Arrange
        List<Activity> stoppedActivities = [];
        using var listener = ActivityBehaviorTestsHelpers.CreateCapturingListener(stoppedActivities);
        var behavior = new ActivityBehavior<ActivityResultTestTypes.Archive, Result>();
        var response = ActivityResultTestTypes.Create(status);

        // Act
        _ = await behavior.Handle(new ActivityResultTestTypes.Archive(), () => ValueTask.FromResult(response), CancellationToken.None);

        // Assert
        stoppedActivities.ShouldHaveSingleItem().GetTagItem(MediatorTelemetry.TagResultStatus).ShouldBe(expected);
    }

    [Fact]
    public async Task An_uninitialized_result_is_tagged_unknown()
    {
        // Arrange
        List<Activity> stoppedActivities = [];
        using var listener = ActivityBehaviorTestsHelpers.CreateCapturingListener(stoppedActivities);
        var behavior = new ActivityBehavior<ActivityResultTestTypes.Archive, Result>();

        // Act
        _ = await behavior.Handle(new ActivityResultTestTypes.Archive(), static () => ValueTask.FromResult(default(Result)), CancellationToken.None);

        // Assert
        stoppedActivities.ShouldHaveSingleItem().GetTagItem(MediatorTelemetry.TagResultStatus).ShouldBe("unknown");
    }

    [Fact]
    public async Task A_response_that_is_not_a_result_has_no_result_status_tag()
    {
        // Arrange
        List<Activity> stoppedActivities = [];
        using var listener = ActivityBehaviorTestsHelpers.CreateCapturingListener(stoppedActivities);
        var behavior = new ActivityBehavior<ActivityTestQuery, int>();

        // Act
        _ = await behavior.Handle(new ActivityTestQuery(1), static () => ValueTask.FromResult(2), CancellationToken.None);

        // Assert
        stoppedActivities.ShouldHaveSingleItem().Tags.ShouldNotContain(static tag => tag.Key == MediatorTelemetry.TagResultStatus);
    }
}
