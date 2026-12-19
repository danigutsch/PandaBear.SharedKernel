using System.Text;

namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Checks that the end of any amount of output is kept.</summary>
public sealed class KeptOutputTests
{
    [Fact]
    public void Output_within_the_limit_is_kept_whole()
    {
        // Arrange
        using var output = new KeptOutput(5);

        // Act
        output.Write("ab"u8);
        output.Write("cde"u8);

        // Assert
        output.ToText().ShouldBe(new SandboxText("abcde", false));
    }

    [Fact]
    public void Longer_output_keeps_its_end()
    {
        // Arrange
        using var output = new KeptOutput(5);

        // Act
        output.Write("abcd"u8);
        output.Write("efg"u8);

        // Assert
        output.ToText().ShouldBe(new SandboxText("cdefg", true));
    }

    [Fact]
    public void One_write_above_the_limit_keeps_its_end()
    {
        // Arrange
        using var output = new KeptOutput(3);

        // Act
        output.Write("a"u8);
        output.Write("bcdefgh"u8);

        // Assert
        output.ToText().ShouldBe(new SandboxText("fgh", true));
    }

    [Fact]
    public void A_character_that_was_cut_is_left_out()
    {
        // Arrange
        using var output = new KeptOutput(4);

        // Act
        output.Write(Encoding.UTF8.GetBytes("a€bc"));

        // Assert
        output.ToText().ShouldBe(new SandboxText("bc", true));
    }
}
