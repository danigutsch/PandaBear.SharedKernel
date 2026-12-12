namespace SharedKernel.CI.Tests.Component;

/// <summary>Guards which test projects own a source project for the coverage gate.</summary>
public sealed class TestOwnershipTests : IDisposable
{
    private readonly RepositoryTestScope scope = new();

    [Fact]
    public void The_source_project_of_a_file_is_the_nearest_project_file_above_it()
    {
        // Arrange
        scope.WriteFile("src/Lib/Lib.csproj", "<Project />");
        scope.WriteFile("src/Lib/Sub/File.cs", "x");
        scope.WriteFile("loose/File.cs", "x");

        // Act
        var nested = TestOwnership.SourceProject(scope.Root, "src/Lib/Sub/File.cs");
        var loose = TestOwnership.SourceProject(scope.Root, "loose/File.cs");
        var removed = TestOwnership.SourceProject(scope.Root, "src/Lib/Removed/File.cs");

        // Assert
        nested.ShouldBe("Lib");
        loose.ShouldBeNull();
        removed.ShouldBe("Lib");
    }

    [Theory]
    [InlineData("X.Tests", "X", true)]
    [InlineData("X.SourceGenerator.Tests.Unit", "X.SourceGenerator", true)]
    [InlineData("X.GeneratorTests", "X.SourceGenerator", false)]
    [InlineData("X.Analyzers.Tests", "X.Analyzers", true)]
    [InlineData("X.Analyzers.Tests", "X", false)]
    [InlineData("X.CodeFixes.Tests", "X.CodeFixes", true)]
    [InlineData("X.Tests.Unit", "X", true)]
    [InlineData("X.Tests.Integration", "X", true)]
    [InlineData("X.Y.Tests.Unit", "X.Y", true)]
    [InlineData("X.Y.Tests.Unit", "X", false)]
    [InlineData("X.Tests.Unit", "X.Tests", false)]
    [InlineData("X.Tests.Unit.Extra", "X", false)]
    [InlineData("X.Tests.", "X", false)]
    [InlineData("X.TestsUnit", "X", false)]
    [InlineData("Tests.Unit", "", false)]
    [InlineData("Y.Tests", "X", false)]
    [InlineData("X", "X", false)]
    [InlineData("X.Testing", "X", false)]
    [InlineData("X.Tests", null, false)]
    public void A_test_project_owns_the_source_project_that_its_name_gives(string testProject, string? sourceProject, bool expected)
    {
        // Arrange
        var ownership = new CoverageOwnership();

        // Act
        var owns = TestOwnership.Owns(ownership, testProject, "src/X/A.cs", sourceProject);

        // Assert
        owns.ShouldBe(expected);
    }

    [Fact]
    public void An_explicit_owner_adds_files_to_a_test_project()
    {
        // Arrange
        var ownership = new CoverageOwnership([new CoverageOwner("Y.Tests", ["src/X/*"])]);

        // Act
        var covers = TestOwnership.Owns(ownership, "Y.Tests", "src/X/A.cs", "X");
        var other = TestOwnership.Owns(ownership, "Y.Tests", "src/Z/A.cs", "Z");
        var unnamed = TestOwnership.Owns(ownership, "Y.Tests", "src/X/A.cs", null);

        // Assert
        covers.ShouldBeTrue();
        other.ShouldBeFalse();
        unnamed.ShouldBeTrue();
    }

    [Fact]
    public void A_non_owner_owns_nothing_even_by_name_or_by_an_explicit_entry()
    {
        // Arrange
        var ownership = new CoverageOwnership([new CoverageOwner("X.Testing", ["src/X/*"])], ["*.Testing", "X.Tests"]);

        // Act
        var byExplicit = TestOwnership.Owns(ownership, "X.Testing", "src/X/A.cs", "X");
        var byName = TestOwnership.Owns(ownership, "X.Tests", "src/X/A.cs", "X");

        // Assert
        byExplicit.ShouldBeFalse();
        byName.ShouldBeFalse();
    }

    /// <inheritdoc />
    public void Dispose() => scope.Dispose();
}
