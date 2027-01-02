namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests a consumer that pins the candidates of two upstream repositories in one feed.</summary>
[TestScope(TestScope.Component)]
public sealed class SeveralUpstreamsTests
{
    private const string New = CandidateStagingScope.Version;
    private const string Old = CandidateAdoptionScenario.PreviousVersion;

    [Fact]
    public async Task Staging_two_pins_puts_the_packages_and_the_pin_of_each_in_one_feed()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var second = scope.AddSecondUpstream("0.2.0-alpha.0.7");

        // Act
        var result = await scope.StageBoth(second, TestContext.Current.CancellationToken, "--feed", scope.Feed);

        // Assert
        result.ShouldSucceed();
        string[] expected = [.. scope.PackageNames, SeveralUpstreamsScenario.Package + ".0.2.0-alpha.0.7.nupkg", Path.GetFileName(scope.PinPath), SeveralUpstreamsScenario.PinName];
        Directory.GetFiles(scope.Output).Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal).ShouldBe(expected.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Two_pins_that_provide_the_same_package_are_refused_before_anything_is_staged()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var second = scope.AddSecondUpstream("0.2.0-alpha.0.7", "PandaBear.SharedKernel.results");

        // Act
        var result = await scope.StageBoth(second, TestContext.Current.CancellationToken, "--feed", scope.Feed);

        // Assert
        result.ShouldFail(2, "both provide the package PandaBear.SharedKernel.results.");
        scope.ShouldHaveNoOutput();
    }

    [Fact]
    public async Task A_package_of_the_second_pin_that_differs_from_its_hash_is_not_staged()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var second = scope.AddSecondUpstream("0.2.0-alpha.0.7", wrongHash: true);

        // Act
        var result = await scope.StageBoth(second, TestContext.Current.CancellationToken, "--feed", scope.Feed);

        // Assert
        result.ShouldFail(2, SeveralUpstreamsScenario.Package + ".0.2.0-alpha.0.7.nupkg does not match its pinned SHA-256 hash.");
        File.Exists(Path.Combine(scope.Output, SeveralUpstreamsScenario.Package + ".0.2.0-alpha.0.7.nupkg")).ShouldBeFalse();
        File.Exists(Path.Combine(scope.Output, SeveralUpstreamsScenario.PinName)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_same_pin_twice_is_refused()
    {
        // Arrange
        using var scope = new CandidateStagingScope();

        // Act
        var result = await scope.StageBoth(scope.PinPath, TestContext.Current.CancellationToken, "--feed", scope.Feed);

        // Assert
        result.ShouldFail(2, "Two pins are named sharedkernel-candidate.json");
        scope.ShouldHaveNoOutput();
    }

    [Theory]
    [InlineData("--repository", CandidateStagingScope.Repository)]
    [InlineData("--library-root", "library")]
    public async Task An_option_that_names_the_source_of_one_candidate_is_refused_with_two_pins(string option, string value)
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var second = scope.AddSecondUpstream("0.2.0-alpha.0.7");

        // Act
        var result = await scope.StageBoth(second, TestContext.Current.CancellationToken, "--forge", "github", option, value);

        // Assert
        result.ShouldFail(1, $"'{option}' names the source of one candidate");
        scope.ShouldHaveNoOutput();
    }

    [Fact]
    public async Task Adopting_one_upstream_leaves_the_other_with_the_same_version_as_it_is()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Scope.AddSecondUpstream(Old);
        var secondPin = consumer.Read(".config/" + SeveralUpstreamsScenario.PinName);
        var other = $"""
            <Project>
              <PropertyGroup>
                <AIVersion Condition="'$(AIVersion)' == ''">{Old}</AIVersion>
                <SharedKernelVersion>{Old}</SharedKernelVersion>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="PandaBear.SharedKernel.Results" Version="$(SharedKernelVersion)" />
                <PackageVersion Include="{SeveralUpstreamsScenario.Package}" Version="$(AIVersion)" />
                <PackageVersion Version="{Old}" Condition="'1' > '0'" Include="{SeveralUpstreamsScenario.Package}" />
                <PackageVersion Include="{SeveralUpstreamsScenario.Package}"><Version>{Old}</Version></PackageVersion>
                <PackageVersion Include="PandaBear.SharedKernel.IO"><Version>moved</Version></PackageVersion>
              </ItemGroup>
            </Project>

            """;
        consumer.Write("Directory.Packages.props", other.Replace("moved", Old, StringComparison.Ordinal));
        consumer.Write(
            ".config/dotnet-tools.json",
            SeveralUpstreamsScenario.ToolManifest(Old));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        consumer.Read("Directory.Packages.props").ShouldBe(
            other.Replace($"<SharedKernelVersion>{Old}", $"<SharedKernelVersion>{New}", StringComparison.Ordinal).Replace("moved", New, StringComparison.Ordinal));
        consumer.Read(".config/dotnet-tools.json").ShouldBe(
            SeveralUpstreamsScenario.ToolManifest(New));
        consumer.Read(".config/" + SeveralUpstreamsScenario.PinName).ShouldBe(secondPin);
        result.Error.ShouldContain($"Another pin has {Old} too", StringComparison.Ordinal);
        File.Exists(Path.Combine(consumer.Scope.Output, "sharedkernel-candidate.json")).ShouldBeTrue("The feed keeps each pin under its file name.");
    }

    [Fact]
    public async Task A_property_that_sets_the_version_of_two_upstreams_stops_the_adoption_before_any_file_changes()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Scope.AddSecondUpstream(Old);
        consumer.Write(
            "Directory.Packages.props",
            $"""
            <Project>
              <PropertyGroup><Shared>{Old}</Shared></PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="PandaBear.SharedKernel.Results" Version="$(Shared)" />
                <PackageVersion Include="{SeveralUpstreamsScenario.Package}" Version="$(Shared)" />
              </ItemGroup>
            </Project>
            """);
        var before = consumer.Files();

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, "The property Shared in Directory.Packages.props sets the version of packages of more than one candidate.");
        consumer.Files().ShouldBe(before);
    }

    [Fact]
    public async Task A_release_that_provides_a_package_of_another_pin_is_refused_before_any_file_changes()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Scope.AddSecondUpstream("0.2.0-alpha.0.7", "PandaBear.SharedKernel.CI.Tool");
        var before = consumer.Files();

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, "both provide the package PandaBear.SharedKernel.CI.Tool.");
        consumer.Files().ShouldBe(before);
    }
}
