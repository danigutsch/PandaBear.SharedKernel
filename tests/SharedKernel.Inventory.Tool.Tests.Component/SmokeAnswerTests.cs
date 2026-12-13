namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the body of an answer is read, so that a body of another shape is missing evidence and never a failure of the check itself.</summary>
public sealed class SmokeAnswerTests
{
    [Theory]
    [InlineData("""{"a":{"b":"value"}}""", "value")]
    [InlineData("""{"a":{"b":7}}""", null)]
    [InlineData("""{"a":"value"}""", null)]
    [InlineData("""{"a":{"b":"one","b":"two"}}""", null)]
    [InlineData("""["a"]""", null)]
    [InlineData("<html>", null)]
    [InlineData("", null)]
    public void A_string_is_read_only_from_an_unambiguous_JSON_object(string body, string? expected)
    {
        // Arrange
        var answer = new SmokeAnswer(200, null, body, []);

        // Act
        var text = answer.Text("a", "b");

        // Assert
        text.ShouldBe(expected);
    }
}
