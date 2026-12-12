namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Pins the Python string semantics that <see cref="PythonText"/> reproduces for the link and reference rules.</summary>
public sealed class PythonTextTests
{
    [Fact]
    public void Trailing_trim_removes_only_the_selected_characters_at_the_end()
    {
        // Act
        var trimmed = PythonText.TrimTrailing(" a b \x1F\t", PythonText.IsSpace);

        // Assert
        trimmed.ShouldBe(" a b");
    }

    [Theory]
    [InlineData("945", true)]
    [InlineData("١٢", true)]
    [InlineData("\U0001D7CE", true)]
    [InlineData("", false)]
    [InlineData("12a", false)]
    public void Digits_are_a_nonempty_run_of_decimal_digits_of_any_script(string value, bool expected)
    {
        // Act
        var digits = PythonText.IsDigits(value);

        // Assert
        digits.ShouldBe(expected);
    }
}
