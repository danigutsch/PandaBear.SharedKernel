namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Verifies the identifiers and time recorded with every lifecycle operation.</summary>
public sealed class DocumentOperationContextTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(129)]
    public void Blank_or_oversized_identifiers_are_refused(int length)
    {
        // Arrange
        var identifier = new string('i', length);

        // Act
        Action actor = () => _ = new DocumentOperationContext(identifier, "request-1", DateTimeOffset.UnixEpoch);
        Action correlation = () => _ = new DocumentOperationContext("staff-1", identifier, DateTimeOffset.UnixEpoch);

        // Assert
        actor.ShouldThrow<ArgumentException>().ParamName.ShouldBe("actorPseudonym");
        correlation.ShouldThrow<ArgumentException>().ParamName.ShouldBe("correlationId");
    }

    [Fact]
    public void The_operation_time_is_kept_in_UTC()
    {
        // Arrange
        var local = new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.FromHours(-3));

        // Act
        var context = new DocumentOperationContext(new string('a', 128), "request-1", local);

        // Assert
        context.OccurredAt.ShouldBe(local);
        context.OccurredAt.Offset.ShouldBe(TimeSpan.Zero);
        context.ActorPseudonym.Length.ShouldBe(128);
    }
}
