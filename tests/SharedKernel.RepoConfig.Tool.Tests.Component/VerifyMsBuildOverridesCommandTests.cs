namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Tests the verify-msbuild-overrides command against seeded Git repositories of MSBuild files.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class VerifyMsBuildOverridesCommandTests
{
    private const string Heading = MsBuildOverrideTestRepository.Heading;

    private const string CentralVersions = """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
          <ItemGroup>
            <PackageVersion Include="A" Version="1.0.0" Condition="'$(UseFloor)' != 'true'" />
            <PackageVersion Include="A" Version="0.9.0" Condition="'$(UseFloor)' == 'true'" />
            <GlobalPackageReference Include="G" Version="2.0.0" />
          </ItemGroup>
        </Project>
        """;

    [Fact]
    public async Task Verify_msbuild_overrides_accepts_central_versions_and_justified_exceptions()
    {
        // Arrange
        using var repository = await MsBuildOverrideTestRepository.Create(
            ("Directory.Packages.props", CentralVersions),
            ("Directory.Build.props", """
                <Project>
                  <PropertyGroup>
                    <!-- The generated sources have no XML documentation. -->
                    <NoWarn>$(NoWarn);CS1591</NoWarn>
                  </PropertyGroup>
                </Project>
                """),
            ("src/Lib/Lib.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <UseFloor>true</UseFloor>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="A" />
                    <!-- version-override: B ships only a prerelease that no other project may take. -->
                    <PackageReference Include="B" VersionOverride="1.0.0-beta.1" />
                    <PackageDownload Include="C" Version="[3.0.0]" />
                    <!-- D is a test-only dependency with a known false positive. -->
                    <PackageReference Include="D" NoWarn="NU1608" />
                  </ItemGroup>
                </Project>
                """),
            ("src/Lib/bin/Generated.csproj", """<Project><ItemGroup><PackageReference Include="A" VersionOverride="2.0.0" /></ItemGroup></Project>"""));

        // Act
        var result = await MsBuildOverrideTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldBe(string.Empty);
        result.StandardOutput.ShouldBe("MSBuild files take package versions from central package management and explain each NoWarn.\n");
    }

    [Fact]
    public async Task Verify_msbuild_overrides_rejects_versions_on_package_references_under_central_package_management()
    {
        // Arrange
        using var repository = await MsBuildOverrideTestRepository.Create(
            ("Directory.Packages.props", CentralVersions),
            ("src/Lib/Lib.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="A" VersionOverride="2.0.0" />
                    <PackageReference Include="B">
                      <VersionOverride Condition="'$(TargetFramework)' == 'net10.0'">1.0.0</VersionOverride>
                    </PackageReference>
                    <PackageReference Include="C" Version="3.0.0" />
                    <PackageReference Update="D">
                      <Version>4.0.0</Version>
                    </PackageReference>
                  </ItemGroup>
                </Project>
                """));

        // Act
        var result = await MsBuildOverrideTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardOutput.ShouldBe(string.Empty);
        MsBuildOverrideTestRepository.ErrorLines(result).ShouldBe(
        [
            Heading,
            "- src/Lib/Lib.csproj: Line 3: PackageReference 'A' sets VersionOverride. Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.",
            "- src/Lib/Lib.csproj: Line 5: PackageReference 'B' sets VersionOverride. Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.",
            "- src/Lib/Lib.csproj: Line 7: PackageReference 'C' sets Version. Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.",
            "- src/Lib/Lib.csproj: Line 9: PackageReference 'D' sets Version. Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.",
        ]);
    }

    [Theory]
    [InlineData("<!-- version-override: too short -->")]
    [InlineData("<!-- The project needs an older version of this package for its consumers. -->")]
    [InlineData("<!-- version-override: B ships only a prerelease that no other project may take. -->\n\n")]
    public async Task Verify_msbuild_overrides_rejects_a_version_override_without_an_adjacent_justification(string comment)
    {
        // Arrange
        using var repository = await MsBuildOverrideTestRepository.Create(
            ("Directory.Packages.props", CentralVersions),
            ("Lib.csproj", "<Project>\n  <ItemGroup>\n    " + comment + "\n    <PackageReference Include=\"B\" VersionOverride=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n"));

        // Act
        var result = await MsBuildOverrideTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1);
        var lines = MsBuildOverrideTestRepository.ErrorLines(result);
        lines.Length.ShouldBe(2, result.StandardError);
        lines[1].ShouldStartWith("- Lib.csproj: Line ", StringComparison.Ordinal);
        lines[1].ShouldContain(": PackageReference 'B' sets VersionOverride.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_msbuild_overrides_accepts_a_version_outside_central_package_management_but_not_a_version_override()
    {
        // Arrange
        using var repository = await MsBuildOverrideTestRepository.Create(
            ("samples/Directory.Packages.props", "<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"A\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n"),
            ("external/Standalone.csproj", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"A\" Version=\"1.0.0\" />\n    <PackageReference Include=\"B\" VersionOverride=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n"),
            ("samples/App/App.csproj", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"A\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n"));

        // Act
        var result = await MsBuildOverrideTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1, "A file under a Directory.Packages.props takes its versions from it; the standalone project does not.");
        MsBuildOverrideTestRepository.ErrorLines(result).ShouldBe(
        [
            Heading,
            "- external/Standalone.csproj: Line 4: PackageReference 'B' sets VersionOverride. Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.",
            "- samples/App/App.csproj: Line 3: PackageReference 'A' sets Version. Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.",
        ]);
    }

    [Fact]
    public async Task Verify_msbuild_overrides_rejects_a_no_warn_without_an_adjacent_explanation()
    {
        // Arrange
        using var repository = await MsBuildOverrideTestRepository.Create(
            ("Directory.Build.props", """
                <Project>
                  <PropertyGroup>
                    <NoWarn>$(NoWarn);CS1591</NoWarn>
                    <!-- Too short. -->
                    <NoWarn>$(NoWarn);CA1062</NoWarn>
                    <!-- Explains a suppression, but a blank line follows it. -->

                    <NoWarn>$(NoWarn);CA2007</NoWarn>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="A" NoWarn="NU1608" />
                    <PackageReference Include="B">
                      <NoWarn>NU1701</NoWarn>
                    </PackageReference>
                  </ItemGroup>
                </Project>
                """));

        // Act
        var result = await MsBuildOverrideTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1);
        MsBuildOverrideTestRepository.ErrorLines(result).ShouldBe(
        [
            Heading,
            "- Directory.Build.props: Line 3: NoWarn has no comment directly above it. Explain the suppression in an XML comment of at least 20 characters.",
            "- Directory.Build.props: Line 5: NoWarn has no comment directly above it. Explain the suppression in an XML comment of at least 20 characters.",
            "- Directory.Build.props: Line 8: NoWarn has no comment directly above it. Explain the suppression in an XML comment of at least 20 characters.",
            "- Directory.Build.props: Line 11: PackageReference 'A' sets NoWarn without a comment directly above it. Explain the suppression in an XML comment of at least 20 characters.",
            "- Directory.Build.props: Line 13: NoWarn has no comment directly above it. Explain the suppression in an XML comment of at least 20 characters.",
        ]);
    }

    [Fact]
    public async Task Verify_msbuild_overrides_reports_a_tracked_msbuild_file_that_is_not_XML()
    {
        // Arrange
        using var repository = await MsBuildOverrideTestRepository.Create(("build/Broken.targets", "<Project>"), ("Other.proj", "<Project />"));

        // Act
        var result = await MsBuildOverrideTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1);
        MsBuildOverrideTestRepository.ErrorLines(result).ShouldBe([Heading, "- build/Broken.targets: Is not valid XML."]);
    }
}
