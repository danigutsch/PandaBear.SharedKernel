namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests that the bytes of a value do not outlive their text.</summary>
[Trait(TestTraitNames.CapabilityName, "SecretRun")]
public sealed class RunValueTests
{
    [Fact]
    public void The_bytes_of_a_taken_value_are_cleared()
    {
        // Arrange
        var bytes = "fixture value\n"u8.ToArray();

        // Act
        var text = RunValue.Take(bytes);

        // Assert
        text.ShouldBe("fixture value");
        bytes.ShouldBe(new byte[bytes.Length]);
    }

    [Fact]
    public void The_bytes_of_a_refused_value_are_cleared()
    {
        // Arrange
        byte[] bytes = [0x61, 0xFF];

        // Act
        Action act = () => _ = RunValue.Take(bytes);

        // Assert
        act.ShouldThrow<InvalidOperationException>();
        bytes.ShouldBe(new byte[bytes.Length]);
    }
}
