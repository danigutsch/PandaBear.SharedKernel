namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards which answers of a forge are worth asking again.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class ForgeExceptionTests
{
    [Theory]
    [InlineData(500, true)]
    [InlineData(503, true)]
    [InlineData(409, false)]
    [InlineData(401, false)]
    public void Only_an_answer_about_the_forge_itself_is_transient(int status, bool transient)
    {
        // Act
        var exception = new ForgeException("answer", status);

        // Assert
        exception.IsTransient.ShouldBe(transient, "an answer about the request does not change when it is asked again");
        exception.Status.ShouldBe(status);
    }

    [Fact]
    public void A_call_without_an_answer_is_transient()
    {
        // Arrange
        var cause = new TimeoutException("slow");

        // Act
        var unanswered = new ForgeException();
        var wrapped = new ForgeException("no answer", cause);

        // Assert
        unanswered.Message.ShouldBe("The forge did not answer.");
        unanswered.IsTransient.ShouldBeTrue();
        wrapped.InnerException.ShouldBe(cause);
        wrapped.IsTransient.ShouldBeTrue();
    }
}
