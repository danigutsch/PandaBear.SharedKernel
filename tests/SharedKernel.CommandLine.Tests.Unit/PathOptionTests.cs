namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>Tests the options that name a file or a directory.</summary>
public sealed class PathOptionTests
{
    private static readonly string WorkingDirectory = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "work"));

    [Fact]
    public void A_relative_path_resolves_against_the_working_directory()
    {
        // Arrange
        DirectoryOption directory = new("--assets", WorkingDirectory);
        FileOption file = new("--list", WorkingDirectory);
        FilesOption files = new("--exclude", WorkingDirectory);

        // Act
        var result = CommandParsing.Parse([directory, file, files], "--assets", "a", "--list", "b", "--exclude", "c", "--exclude", "d");

        // Assert
        result.Errors.ShouldBeEmpty();
        result.GetValue(directory).ShouldBe(Path.Combine(WorkingDirectory, "a"));
        result.GetValue(file).ShouldBe(Path.Combine(WorkingDirectory, "b"));
        result.GetValue(files).ShouldNotBeNull().ShouldBe([Path.Combine(WorkingDirectory, "c"), Path.Combine(WorkingDirectory, "d")]);
    }

    [Fact]
    public void Without_a_working_directory_the_path_stays_as_it_was_given()
    {
        // Arrange
        FileOption file = new("--output", workingDirectory: null);

        // Act
        var result = CommandParsing.Parse([file], "--output", "logs/out.txt");

        // Assert
        result.GetValue(file).ShouldBe("logs/out.txt");
    }

    [Theory]
    [InlineData("", " requires a {0} path.")]
    [InlineData(" ", " requires a {0} path.")]
    [InlineData("a\0b", " path contains a null character.")]
    public void A_value_that_names_no_path_is_a_parse_error(string value, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(expected);
        DirectoryOption directory = new("--assets", WorkingDirectory);
        FileOption file = new("--list", WorkingDirectory);
        FilesOption files = new("--exclude", WorkingDirectory);

        // Act
        var directoryResult = CommandParsing.Parse([directory], "--assets", value);
        var fileResult = CommandParsing.Parse([file], "--list", value);
        var filesResult = CommandParsing.Parse([files], "--exclude", "valid", "--exclude", value);

        // Assert
        directoryResult.ShouldFailWith("--assets" + expected.Replace("{0}", "directory", StringComparison.Ordinal));
        fileResult.ShouldFailWith("--list" + expected.Replace("{0}", "file", StringComparison.Ordinal));
        filesResult.ShouldFailWith("--exclude" + expected.Replace("{0}", "file", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, "-")]
    [InlineData(false, null)]
    public void A_dash_is_standard_input_only_where_the_option_accepts_it(bool accepts, string? expected)
    {
        // Arrange
        FileOption file = new("--list", WorkingDirectory) { AcceptsStandardInput = accepts };

        // Act
        var result = CommandParsing.Parse([file], "--list", "-");

        // Assert
        result.GetValue(file).ShouldBe(expected ?? Path.Combine(WorkingDirectory, "-"));
    }

    [Fact]
    public void A_relative_working_directory_is_refused()
    {
        // Act
        Action act = () => _ = new FileOption("--list", "relative");
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("workingDirectory");
    }
}
