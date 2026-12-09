using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves which failures an input read reports, and that the diagnostic never carries a path.</summary>
public sealed class AccessInputFailureTests
{
    [Fact]
    public void Reading_failures_are_handled_and_anything_else_is_not()
    {
        AccessInputFailure.Handles(new FileNotFoundException()).ShouldBeTrue();
        AccessInputFailure.Handles(new UnauthorizedAccessException()).ShouldBeTrue();
        AccessInputFailure.Handles(new FormatException()).ShouldBeTrue();
        AccessInputFailure.Handles(new ArgumentException("x")).ShouldBeTrue();
        AccessInputFailure.Handles(new NotSupportedException()).ShouldBeTrue();
        AccessInputFailure.Handles(new DecoderFallbackException()).ShouldBeTrue();
        AccessInputFailure.Handles(new InvalidOperationException()).ShouldBeFalse();
    }

    [Theory]
    [InlineData("format", "Invalid thing: a stated reason")]
    [InlineData("stated", "Invalid thing: The file is a symbolic link.")]
    [InlineData("framework", "Invalid thing: The file cannot be read.")]
    [InlineData("missing", "Invalid thing: The file cannot be read.")]
    public async Task Only_a_stated_reason_is_shown_and_a_framework_message_that_may_name_a_path_is_not(string kind, string expected)
    {
        ArgumentNullException.ThrowIfNull(kind);
        Exception exception = kind switch
        {
            "format" => new FormatException("a stated reason"),
            "stated" => new IOException("The file is a symbolic link."),
            "framework" => new IOException("Could not find file '/private/place'."),
            _ => new FileNotFoundException("/private/place")
        };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var code = await AccessInputFailure.Report(new InvocationConfiguration { Output = output, Error = error }, "thing", exception, TestContext.Current.CancellationToken);
        code.ShouldBe(1);
        error.ToString().Trim().ShouldBe(expected);
        output.ToString().ShouldBeEmpty();
    }
}
