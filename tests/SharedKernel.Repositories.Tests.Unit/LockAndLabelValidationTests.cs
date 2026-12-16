namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Pins which lock policy rules and repository labels the consumer configuration refuses.</summary>
public sealed class LockAndLabelValidationTests
{
    private const string ProjectPathRequirement =
        "must be a repository-relative project file path with '/' separators and without empty, '.', or '..' segments.";

    [Fact]
    public void Valid_runtime_identifier_rules_are_accepted()
    {
        // Arrange
        LockRuntimeIdentifierRule[] rules =
        [
            new("src/App/App.csproj", ["linux-x64", "win_x64", "osx.14-arm64"]),
            new("src/Other/Other.fsproj", ["linux-arm64"])
        ];

        // Act
        var failure = Record.Exception(() => LockAndLabelValidation.ValidateLockRuntimeIdentifiers(rules));

        // Assert
        failure.ShouldBeNull();
    }

    [Theory]
    [InlineData("../App.csproj")]
    [InlineData("src\\App.csproj")]
    [InlineData("src/App/App.cs")]
    public void A_runtime_identifier_rule_must_name_a_repository_relative_project_file(string project)
    {
        // Arrange
        LockRuntimeIdentifierRule[] rules = [new(project, ["linux-x64"])];
        var validate = () => LockAndLabelValidation.ValidateLockRuntimeIdentifiers(rules);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.lockRuntimeIdentifiers[0].project " + ProjectPathRequirement, StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_cannot_have_two_runtime_identifier_rules()
    {
        // Arrange
        LockRuntimeIdentifierRule[] rules = [new("src/App/App.csproj", ["linux-x64"]), new("src/App/App.csproj", ["win-x64"])];
        var validate = () => LockAndLabelValidation.ValidateLockRuntimeIdentifiers(rules);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.lockRuntimeIdentifiers[1].project repeats a project.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData]
    [InlineData("")]
    [InlineData("linux x64")]
    [InlineData("linux/x64")]
    public void A_runtime_identifier_rule_needs_identifiers_of_letters_digits_and_separators(params string[] identifiers)
    {
        // Arrange
        LockRuntimeIdentifierRule[] rules = [new("src/App/App.csproj", identifiers)];
        var validate = () => LockAndLabelValidation.ValidateLockRuntimeIdentifiers(rules);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.lockRuntimeIdentifiers[0].runtimeIdentifiers must name at least one runtime identifier", StringComparison.Ordinal);
    }

    [Fact]
    public void Valid_lock_exempt_projects_are_accepted()
    {
        // Arrange
        string[] projects = ["src/A/A.csproj", "src/B/B.fsproj"];

        // Act
        var failure = Record.Exception(() => LockAndLabelValidation.ValidateLockExemptProjects(projects));

        // Assert
        failure.ShouldBeNull();
    }

    [Theory]
    [InlineData("src/A/A.cs")]
    [InlineData("/src/A/A.csproj")]
    [InlineData("src/../A.csproj")]
    public void A_lock_exempt_project_must_be_a_repository_relative_project_file(string project)
    {
        // Arrange
        string[] projects = ["src/Valid/Valid.csproj", project];
        var validate = () => LockAndLabelValidation.ValidateLockExemptProjects(projects);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.lockExemptProjects[1] " + ProjectPathRequirement, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lock_exempt_project_cannot_be_listed_twice()
    {
        // Arrange
        string[] projects = ["src/A/A.csproj", "src/A/A.csproj"];
        var validate = () => LockAndLabelValidation.ValidateLockExemptProjects(projects);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.lockExemptProjects[1] repeats a project.", StringComparison.Ordinal);
    }

    [Fact]
    public void Valid_labels_are_accepted()
    {
        // Arrange
        RepositoryLabel[] labels = [new("bug", "d73a4a", "Something is broken"), new("docs", "0075CA", string.Empty)];

        // Act
        var failure = Record.Exception(() => LockAndLabelValidation.Validate(labels));

        // Assert
        failure.ShouldBeNull();
    }

    [Fact]
    public void At_least_one_label_is_required()
    {
        // Arrange
        var validate = () => LockAndLabelValidation.Validate([]);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.labels must name at least one label.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" padded")]
    [InlineData("tab\there")]
    public void A_label_name_must_be_short_and_free_of_control_characters_and_padding(string name)
    {
        // Arrange
        RepositoryLabel[] labels = [new(name, "d73a4a", string.Empty)];
        var validate = () => LockAndLabelValidation.Validate(labels);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.labels[0].name must be 1 to 50 characters", StringComparison.Ordinal);
    }

    [Fact]
    public void A_label_name_longer_than_fifty_characters_is_refused()
    {
        // Arrange
        RepositoryLabel[] labels = [new(new string('n', 51), "d73a4a", string.Empty)];
        var validate = () => LockAndLabelValidation.Validate(labels);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.labels[0].name must be 1 to 50 characters", StringComparison.Ordinal);
    }

    [Fact]
    public void Label_names_that_differ_only_in_case_repeat_a_label()
    {
        // Arrange
        RepositoryLabel[] labels = [new("Bug", "d73a4a", string.Empty), new("bug", "d73a4a", string.Empty)];
        var validate = () => LockAndLabelValidation.Validate(labels);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.labels[1].name repeats a label name that differs only in case.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("d73a4")]
    [InlineData("d73a4a0")]
    [InlineData("#d73a4a")]
    [InlineData("zzzzzz")]
    public void A_label_colour_is_six_hexadecimal_digits(string color)
    {
        // Arrange
        RepositoryLabel[] labels = [new("bug", color, string.Empty)];
        var validate = () => LockAndLabelValidation.Validate(labels);

        // Act
        var failure = validate.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("$.labels[0].color must be six hexadecimal digits without '#'.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_label_description_is_at_most_one_hundred_characters_without_control_characters()
    {
        // Arrange
        RepositoryLabel[] tooLong = [new("bug", "d73a4a", new string('d', 101))];
        RepositoryLabel[] control = [new("bug", "d73a4a", "line\nbreak")];
        var validateLong = () => LockAndLabelValidation.Validate(tooLong);
        var validateControl = () => LockAndLabelValidation.Validate(control);

        // Act
        var longFailure = validateLong.ShouldThrow<InvalidOperationException>();
        var controlFailure = validateControl.ShouldThrow<InvalidOperationException>();

        // Assert
        longFailure.Message.ShouldContain("$.labels[0].description must be at most 100 characters", StringComparison.Ordinal);
        controlFailure.Message.ShouldContain("$.labels[0].description must be at most 100 characters", StringComparison.Ordinal);
    }
}
