using System.CommandLine;
using System.Text;

namespace SharedKernel.Custody.Tests.Component;

/// <summary>Proves which failures an input read reports, and that the diagnostic never carries a path.</summary>
public sealed class InputFailureTests
{
    [Fact]
    public void Reading_failures_are_handled_and_anything_else_is_not()
    {
        // Act, Assert
        InputFailure.Handles(new FileNotFoundException()).ShouldBeTrue();
        InputFailure.Handles(new UnauthorizedAccessException()).ShouldBeTrue();
        InputFailure.Handles(new FormatException()).ShouldBeTrue();
        InputFailure.Handles(new ArgumentException("x")).ShouldBeTrue();
        InputFailure.Handles(new NotSupportedException()).ShouldBeTrue();
        InputFailure.Handles(new DecoderFallbackException()).ShouldBeTrue();
        InputFailure.Handles(new InvalidOperationException()).ShouldBeFalse();
    }

    [Fact]
    public void The_message_names_a_stated_reason_and_hides_any_other()
    {
        // Act, Assert
        InputFailure.Message("thing", new FormatException("a stated reason")).ShouldBe("Invalid thing: a stated reason");
        InputFailure.Message("thing", new IOException("Could not find file '/private/place'.")).ShouldBe("Invalid thing.");
    }

    [Fact]
    public void An_input_file_exception_keeps_its_message_and_its_cause_and_is_handled()
    {
        // Arrange
        var cause = new FileNotFoundException("Could not find file '/private/place'.");

        // Act
        var stated = new InputFileException("The file cannot be read.", cause);
        var unstated = new InputFileException();

        // Assert
        stated.Message.ShouldBe("The file cannot be read.");
        stated.InnerException.ShouldBeSameAs(cause);
        unstated.InnerException.ShouldBeNull();
        InputFailure.Handles(stated).ShouldBeTrue();
        InputFailure.Handles(unstated).ShouldBeTrue();
    }

    [Theory]
    [InlineData("format", "Invalid thing: a stated reason")]
    [InlineData("stated", "Invalid thing: The file is a symbolic link.")]
    [InlineData("framework", "Invalid thing: The file cannot be read.")]
    [InlineData("framework that names a path", "Invalid thing: The file cannot be read.")]
    [InlineData("missing", "Invalid thing: The file cannot be read.")]
    public async Task Only_a_stated_reason_is_shown_and_a_framework_message_that_may_name_a_path_is_not(string kind, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(kind);
        Exception exception = kind switch
        {
            "format" => new FormatException("a stated reason"),
            "stated" => new InputFileException("The file is a symbolic link."),
            "framework" => new IOException("Could not find file '/private/place'."),
            "framework that names a path" => new IOException("The file '/private/place' already exists."),
            _ => new FileNotFoundException("/private/place")
        };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var code = await InputFailure.Report(new InvocationConfiguration { Output = output, Error = error }, "thing", exception, TestContext.Current.CancellationToken);

        // Assert
        code.ShouldBe(2);
        error.ToString().Trim().ShouldBe(expected);
        output.ToString().ShouldBeEmpty();
    }
}
