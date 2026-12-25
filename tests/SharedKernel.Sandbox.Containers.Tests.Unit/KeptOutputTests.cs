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

    [Fact]
    public void A_kept_end_that_is_only_the_rest_of_a_cut_character_is_empty()
    {
        // Arrange
        using var output = new KeptOutput(2);

        // Act
        output.Write(Encoding.UTF8.GetBytes("€"));

        // Assert
        output.ToText().ShouldBe(new SandboxText(string.Empty, true));
    }

    [Fact]
    public void Output_stays_marked_as_shortened()
    {
        // Arrange
        using var output = new KeptOutput(3);

        // Act
        output.Write("abcd"u8);
        output.Write("e"u8);

        // Assert
        output.ToText().ShouldBe(new SandboxText("cde", true));
    }

    [Fact]
    public void Whole_output_keeps_bytes_that_are_no_text()
    {
        // Arrange
        using var output = new KeptOutput(5);

        // Act
        output.Write([0x80, (byte)'a']);

        // Assert
        output.ToText().ShouldBe(new SandboxText("\uFFFDa", false));
    }

    [Fact]
    public async Task Output_is_taken_until_it_is_canceled()
    {
        // Arrange
        using var output = new KeptOutput(5);
        Func<Task> late = async () => await output.WriteAsync("d"u8.ToArray(), new CancellationToken(canceled: true));

        // Act
        await output.WriteAsync("abc"u8.ToArray(), TestContext.Current.CancellationToken);
        await late.ShouldThrow<OperationCanceledException>();

        // Assert
        output.ToText().ShouldBe(new SandboxText("abc", false));
        (output.CanRead, output.CanSeek, output.CanWrite).ShouldBe((false, false, true));
    }
}
