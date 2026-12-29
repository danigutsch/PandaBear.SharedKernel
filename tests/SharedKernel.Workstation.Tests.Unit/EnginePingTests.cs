namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests <see cref="EnginePing"/> against a pipe of this process.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EnginePingTests
{
    [Theory]
    [InlineData("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nOK", true)]
    [InlineData("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nNO", false)]
    [InlineData("HTTP/1.1 500 Internal Server Error\r\nContent-Length: 2\r\n\r\nOK", false)]
    [InlineData("SSH-2.0-example\r\n", false)]
    [InlineData("", false)]
    public async Task Only_the_answer_of_an_engine_counts(string answer, bool expected)
    {
        // Arrange
        await using EngineDouble engine = new(answer);

        // Act
        var isAnswered = await EnginePing.Answers(engine.Name, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var request = await engine.Request;

        // Assert
        isAnswered.ShouldBe(expected);
        request.ShouldStartWith("GET /_ping HTTP/1.1\r\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pipe_that_nobody_serves_is_no_answer()
    {
        // Arrange
        var name = EngineDouble.FreeName();

        // Act
        var isAnswered = await EnginePing.Answers(name, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        // Assert
        isAnswered.ShouldBeFalse();
    }
}
