using SharedKernel.Testing.Packaging;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Tests;

/// <summary>
/// Tests the build asset of the packed <c>PandaBear.SharedKernel.GovernedLiterals.Build</c> package that records the compiler inputs of a project.
/// </summary>
/// <param name="packageFeed">The fixture that packs the package into a local feed.</param>
[TestScope(TestScope.Unit)]
[Trait(TestTraitNames.CategoryName, "PackageConsumption")]
public sealed class GovernedLiteralInputsPackageTests(GovernedLiteralsPackageFeedFixture packageFeed)
    : IClassFixture<GovernedLiteralsPackageFeedFixture>
{
    private const string Source = "namespace Consumer;\n\npublic static class Owner\n{\n    public const string Name = \"owner\";\n}\n";

    [Fact]
    public async Task An_opted_in_project_records_its_compiler_inputs_in_the_configured_root()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var workspace = packageFeed.CreateWorkspace("Opted.In");
        workspace.WriteProject(GovernedLiteralsConsumerProject.Create(workspace, $"<RecordGovernedLiteralInputs>true</RecordGovernedLiteralInputs><GovernedLiteralInputsRoot>{root.Path}</GovernedLiteralInputsRoot><DefineConstants>$(DefineConstants);GOVERNED</DefineConstants>"), ("Owner.cs", Source));

        // Act
        var output = await workspace.Build();
        var manifest = Path.Combine(root.Path, "Debug", "Opted.In", TestTargetFramework.Moniker + ".inputs");
        var compilation = GovernedLiteralManifest.Compile(manifest);

        // Assert
        output.ShouldContain("Build succeeded.", StringComparison.Ordinal);
        var lines = await File.ReadAllLinesAsync(manifest, TestContext.Current.CancellationToken);
        lines.ShouldContain("assembly|Opted.In");
        lines.ShouldContain(line => line.StartsWith("defines|", StringComparison.Ordinal) && line.Contains("GOVERNED", StringComparison.Ordinal));
        lines.ShouldContain(line => line.StartsWith("source|", StringComparison.Ordinal) && line.EndsWith("Owner.cs", StringComparison.Ordinal));
        lines.ShouldContain(line => line.StartsWith("reference|", StringComparison.Ordinal) && line.EndsWith("System.Runtime.dll", StringComparison.Ordinal));
        compilation.AssemblyName.ShouldBe("Opted.In");
        compilation.GetTypeByMetadataName("Consumer.Owner").ShouldNotBeNull();
    }

    [Fact]
    public async Task An_opted_in_project_without_a_root_records_under_its_intermediate_output()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("Default.Root");
        workspace.WriteProject(GovernedLiteralsConsumerProject.Create(workspace, "<RecordGovernedLiteralInputs>true</RecordGovernedLiteralInputs>"), ("Owner.cs", Source));

        // Act
        _ = await workspace.Build();
        var manifests = workspace.GetGeneratedFiles("*.inputs");

        // Assert
        var manifest = manifests.ShouldHaveSingleItem();
        manifest.ShouldEndWith(Path.Combine("obj", "governed-literals", "Debug", "Default.Root", TestTargetFramework.Moniker + ".inputs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_project_that_does_not_opt_in_records_nothing()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var workspace = packageFeed.CreateWorkspace("Not.Opted.In");
        workspace.WriteProject(GovernedLiteralsConsumerProject.Create(workspace, $"<GovernedLiteralInputsRoot>{root.Path}</GovernedLiteralInputsRoot>"), ("Owner.cs", Source));

        // Act
        var output = await workspace.Build();

        // Assert
        output.ShouldContain("Build succeeded.", StringComparison.Ordinal);
        workspace.GetGeneratedFiles("*.inputs").ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(root.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_project_that_references_only_the_package_restores_no_roslyn_package()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("No.Roslyn");
        workspace.WriteProject(GovernedLiteralsConsumerProject.Create(workspace, "<RecordGovernedLiteralInputs>true</RecordGovernedLiteralInputs>"), ("Owner.cs", Source));

        // Act
        _ = await workspace.Build();
        var assets = await File.ReadAllTextAsync(workspace.GetGeneratedFiles("project.assets.json").ShouldHaveSingleItem(), TestContext.Current.CancellationToken);

        // Assert
        assets.ShouldContain("PandaBear.SharedKernel.GovernedLiterals.Build", StringComparison.Ordinal);
        assets.ShouldNotContain("Microsoft.CodeAnalysis", StringComparison.Ordinal);
    }
}
