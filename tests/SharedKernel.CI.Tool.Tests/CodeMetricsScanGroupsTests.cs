using SharedKernel.CodeMetrics;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Specifies which projects a metrics scan may build at the same time.</summary>
[TestScope(TestScope.Component)]
public sealed class CodeMetricsScanGroupsTests
{
    private const string Library = "Microsoft.NET.Sdk";

    [Theory]
    [InlineData("Microsoft.NET.Sdk.Razor")]
    [InlineData("Microsoft.NET.Sdk.Web")]
    [InlineData("Microsoft.NET.Sdk.BlazorWebAssembly")]
    public void Projects_that_build_the_same_static_web_assets_share_a_process(string sdk)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var plain = RestoredProjectFile.Write(scope.Path, "Plain", Library);
        var assets = RestoredProjectFile.Write(scope.Path, "Assets", sdk);
        var other = RestoredProjectFile.Write(scope.Path, "Other", Library);
        var consumer = RestoredProjectFile.Write(scope.Path, "Consumer", Library, reference: "../Assets/Assets.csproj");

        // Act
        var groups = ScanGroups.Split([plain, assets, other, consumer], processes: 3);

        // Assert
        groups.Count.ShouldBe(3);
        groups[0].ToArray().ShouldBe([assets, consumer]);
        groups.Skip(1).Select(static group => group.ShouldHaveSingleItem()).ToArray().ShouldBe([plain, other]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Projects_without_static_web_assets_use_every_process(int processes)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        (string, string)[] projects =
        [
            RestoredProjectFile.Write(scope.Path, "One", Library),
            RestoredProjectFile.Write(scope.Path, "Three", Library),
            RestoredProjectFile.Write(scope.Path, "Two", Library),
        ];

        // Act
        var groups = ScanGroups.Split(projects, processes);

        // Assert
        groups.Count.ShouldBe(processes);
        groups.SelectMany(static group => group).Order().ToArray().ShouldBe(projects);
    }
}
