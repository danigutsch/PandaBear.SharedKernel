using System.Diagnostics;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tests the tag redaction applied by <see cref="ActivityPrivacyProcessor"/> when an activity ends.</summary>
public sealed class ActivityPrivacyProcessorTests
{
    [Fact]
    public void Additional_policy_cannot_disable_baseline_redaction()
    {
        // Arrange
        using var activity = new Activity("operation");
        activity.SetTag("authorization", "secret");
        activity.SetTag("operation.result", "success");
        using var processor = new ActivityPrivacyProcessor(_ => false);

        // Act
        processor.OnEnd(activity);

        // Assert
        activity.GetTagItem("authorization").ShouldBeNull();
        activity.GetTagItem("operation.result").ShouldBe("success");
    }

    [Fact]
    public void Application_policy_adds_redaction_without_changing_safe_attributes()
    {
        // Arrange
        using var activity = new Activity("operation");
        activity.SetTag("private.identifier", "secret");
        activity.SetTag("operation.result", "success");
        using var processor = new ActivityPrivacyProcessor(name => name == "private.identifier");

        // Act
        processor.OnEnd(activity);

        // Assert
        activity.GetTagItem("private.identifier").ShouldBeNull();
        activity.GetTagItem("operation.result").ShouldBe("success");
    }

    [Fact]
    public void A_missing_activity_is_ignored()
    {
        // Arrange
        using var processor = new ActivityPrivacyProcessor();

        // Act
        var exception = Record.Exception(() => processor.OnEnd(null!));

        // Assert
        exception.ShouldBeNull();
    }

    [Theory]
    [InlineData(ActivityKind.Client, null)]
    [InlineData(ActivityKind.Internal, "postgresql")]
    [InlineData(ActivityKind.Server, "postgresql")]
    public void Only_a_client_activity_of_postgresql_gets_the_bounded_name(ActivityKind kind, string? system)
    {
        // Arrange
        using var source = new ActivitySource($"privacy-kind-{Guid.NewGuid():N}");
        using var listener = new ActivityListener
        {
            ShouldListenTo = candidate => ReferenceEquals(candidate, source),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        using var activity = source.StartActivity("SELECT tours", kind).ShouldNotBeNull();
        activity.SetTag("db.system.name", system);
        activity.SetTag("server.address", "db.internal");
        using var processor = new ActivityPrivacyProcessor();

        // Act
        processor.OnEnd(activity);

        // Assert
        activity.DisplayName.ShouldBe("SELECT tours");
        activity.GetTagItem("server.address").ShouldBe("db.internal");
    }

    [Fact]
    public void Every_oversized_error_type_is_bounded_when_names_differ_only_by_case()
    {
        // Arrange
        using var activity = new Activity("operation");
        activity.SetTag("error.type", new string('a', 300));
        activity.SetTag("Error.Type", new string('b', 300));
        using var processor = new ActivityPrivacyProcessor();

        // Act
        processor.OnEnd(activity);

        // Assert
        activity.GetTagItem("error.type").ShouldBe(new string('a', 256));
        activity.GetTagItem("Error.Type").ShouldBe(new string('b', 256));
    }
}
