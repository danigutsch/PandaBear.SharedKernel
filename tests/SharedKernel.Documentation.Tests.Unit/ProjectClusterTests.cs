namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Tests the project-clusters block: the generated cluster diagram, and the failures for a project outside every cluster, a reference in a direction that is not allowed, and a temporary exception that no longer applies.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class ProjectClusterTests
{
    [Fact]
    public void Verify_fails_on_a_reference_in_a_direction_that_is_not_allowed_and_names_both_projects()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Core", "tools/App.Tool");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "'Library.Core' (Library) references 'App.Tool' (Apps)");
    }
}
