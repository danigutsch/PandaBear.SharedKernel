namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Tests which directories belong to one declared cluster.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class ProjectClusterDirectoriesTests
{
    [Fact]
    public void A_cluster_owns_its_projects_and_the_tests_that_carry_their_names()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Core.App");
        repository.ReplaceInConfig("\"projects\": [\"App*\"]", "\"projects\": [\"App*\", \"Library.Core.App\"]");
        repository.WriteProject("tests/Library.Core.Tests");
        repository.WriteProject("tests/Library.Core.App.Tests");
        repository.WriteProject("tests/App.Tool.Tests");
        repository.WriteProject("tests/Shared.Host");

        // Act
        var library = repository.ReadDirectories("Library");
        var apps = repository.ReadDirectories("Apps");

        // Assert
        library.Directories.ShouldBe(["src/Library.Core/", "tests/Library.Core.Tests/"]);
        apps.Directories.ShouldBe(["src/Library.Core.App/", "tests/App.Tool.Tests/", "tests/Library.Core.App.Tests/", "tools/App.Tool/"]);
        library.UnplacedTests.ShouldBe(["tests/Shared.Host/"]);
    }

    [Theory]
    [InlineData("src/Library.Core/App.Nested")]
    [InlineData("src/Library.Core/Shared.Host")]
    public void A_project_of_another_cluster_inside_a_kept_directory_is_refused(string nested)
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig("\"projects\": [\"App*\"]", "\"projects\": [\"App*\", \"Shared*\"]");
        repository.WriteProject(nested);

        // Act
        Action read = () => repository.ReadDirectories("Library");

        // Assert
        read.ShouldThrow<InvalidOperationException>().Message.ShouldContain($"{nested}/ does not belong to cluster 'Library'", StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_cluster_is_refused()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();

        // Act
        Action read = () => repository.ReadDirectories("Missing");

        // Assert
        read.ShouldThrow<InvalidOperationException>().Message.ShouldContain("declares no cluster 'Missing'", StringComparison.Ordinal);
    }

    [Fact]
    public void A_configuration_without_clusters_is_refused()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig("\"clusters\": [", "\"clusters\": [], \"previous\": [");

        // Act
        Action read = () => repository.ReadDirectories("Library");

        // Assert
        read.ShouldThrow<InvalidOperationException>().Message.ShouldContain("declares no project clusters", StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_in_no_cluster_is_refused()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Stray");

        // Act
        Action read = () => repository.ReadDirectories("Library");

        // Assert
        read.ShouldThrow<InvalidOperationException>().Message.ShouldContain("Project 'Stray' belongs to no cluster.", StringComparison.Ordinal);
    }
}
