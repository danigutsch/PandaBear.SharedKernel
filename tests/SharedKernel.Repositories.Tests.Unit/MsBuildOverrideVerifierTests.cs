namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests the MSBuild override rules of <see cref="MsBuildOverrideVerifier"/> against disposable Git repositories.</summary>
public sealed class MsBuildOverrideVerifierTests
{
    private const string NoWarnRemedy = "Explain the suppression in an XML comment of at least 20 characters.";

    private const string CentralVersions = """
        <Project>
          <ItemGroup>
            <PackageVersion Include="A" Version="1.0.0" />
          </ItemGroup>
        </Project>
        """;

    [Fact]
    public async Task Verify_requires_a_root_path()
    {
        // Arrange
        Func<Task> verify = async () => await MsBuildOverrideVerifier.Verify(string.Empty, TestContext.Current.CancellationToken);

        // Act
        var exception = await verify.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("rootPath");
    }

    [Fact]
    public async Task Package_versions_under_central_package_management_need_a_marked_justification_directly_above_them()
    {
        // Arrange
        using var repository = await MsBuildOverrideRepository.Create(
            ("Directory.Packages.props", CentralVersions),
            ("src/Lib/Lib.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="A" />
                    <PackageReference Include="B" Version="1.0.0" />
                    <PackageReference Include="C" VersionOverride="1.0.0" />
                    <PackageReference Update="D">
                      <Version>1.0.0</Version>
                    </PackageReference>
                    <PackageReference Include="E">
                      <VersionOverride>1.0.0</VersionOverride>
                      <PrivateAssets>all</PrivateAssets>
                    </PackageReference>
                    <PackageReference>
                      <Version>1.0.0</Version>
                    </PackageReference>
                    <!-- version-override: F needs the prerelease that fixes its parser. -->
                    <PackageReference Include="F" VersionOverride="2.0.0-beta.1" />
                    <!--
                      version-override: G stays on the release that its native library supports.
                    -->
                    <PackageReference Include="G" Version="2.0.0" />
                    <!-- version-override: too short -->
                    <PackageReference Include="H" Version="1.0.0" />
                    <!-- I needs an older version than every other project takes. -->
                    <PackageReference Include="I" Version="1.0.0" />
                    <!-- version-override: J stays on a version that this comment explains in full. -->

                    <PackageReference Include="J" Version="1.0.0" />
                    <PackageReference Include="K">
                      <!-- version-override: K takes the version its analyzers were tested with. -->
                      <Version>1.0.0</Version>
                    </PackageReference>
                    <PackageDownload Include="L" Version="[1.0.0]" />
                  </ItemGroup>
                  <PropertyGroup>
                    <Version>1.0.0</Version>
                  </PropertyGroup>
                </Project>
                """));

        // Act
        var issues = await MsBuildOverrideVerifier.Verify(repository.RootPath, TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldBe(
        [
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 4, "'B' ", "Version"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 5, "'C' ", "VersionOverride"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 7, "'D' ", "Version"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 10, "'E' ", "VersionOverride"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 14, string.Empty, "Version"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 23, "'H' ", "Version"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 25, "'I' ", "Version"),
            MsBuildOverrideRepository.VersionIssue("src/Lib/Lib.csproj", 28, "'J' ", "Version"),
        ], "Only a version-override comment of 20 characters ending on the line above a version justifies it.");
    }

    [Fact]
    public async Task Outside_central_package_management_only_a_version_override_is_reported()
    {
        // Arrange
        using var repository = await MsBuildOverrideRepository.Create(
            ("samples/Directory.Packages.props", CentralVersions),
            ("samples/App/App.csproj", """
                <Project>
                  <ItemGroup>
                    <PackageReference Include="A" Version="1.0.0" />
                  </ItemGroup>
                </Project>
                """),
            ("tools/Tool.csproj", """
                <Project>
                  <ItemGroup>
                    <PackageReference Include="A" Version="1.0.0" />
                    <PackageReference Include="B">
                      <Version>1.0.0</Version>
                    </PackageReference>
                    <PackageReference Include="C">
                      <VersionOverride>1.0.0</VersionOverride>
                    </PackageReference>
                    <PackageReference Include="D" VersionOverride="1.0.0" />
                  </ItemGroup>
                </Project>
                """),
            ("Standalone.proj", """
                <Project>
                  <ItemGroup>
                    <PackageReference Include="E" Version="1.0.0" />
                  </ItemGroup>
                </Project>
                """));

        // Act
        var issues = await MsBuildOverrideVerifier.Verify(repository.RootPath, TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldBe(
        [
            MsBuildOverrideRepository.VersionIssue("samples/App/App.csproj", 3, "'A' ", "Version"),
            MsBuildOverrideRepository.VersionIssue("tools/Tool.csproj", 8, "'C' ", "VersionOverride"),
            MsBuildOverrideRepository.VersionIssue("tools/Tool.csproj", 10, "'D' ", "VersionOverride"),
        ], "A Directory.Packages.props governs its own directory and those below it, and a VersionOverride is always an exception.");
    }

    [Fact]
    public async Task NoWarn_elements_and_attributes_need_an_explaining_comment_directly_above_them()
    {
        // Arrange
        using var repository = await MsBuildOverrideRepository.Create(("Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <!-- Generated sources have no XML documentation comments. -->
                <NoWarn>$(NoWarn);CS1591</NoWarn>
                <NoWarn>$(NoWarn);CA1062</NoWarn>
                <!-- Too short. -->
                <NoWarn>$(NoWarn);CA2007</NoWarn>
              </PropertyGroup>
              <ItemGroup>
                <!-- The reference is only for its build-time analyzers. -->
                <ProjectReference Include="../Analyzers/Analyzers.csproj" NoWarn="NU1701" />
                <ProjectReference Include="../Other/Other.csproj" NoWarn="NU1701" />
                <Compile Remove="Legacy/**" NoWarn="CS0618" />
                <PackageReference Include="A" NoWarn="NU1608" />
              </ItemGroup>
            </Project>
            """));

        // Act
        var issues = await MsBuildOverrideVerifier.Verify(repository.RootPath, TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldBe(
        [
            new VerificationIssue("Directory.Build.props", $"Line 5: NoWarn has no comment directly above it. {NoWarnRemedy}"),
            new VerificationIssue("Directory.Build.props", $"Line 7: NoWarn has no comment directly above it. {NoWarnRemedy}"),
            new VerificationIssue(
                "Directory.Build.props", $"Line 12: ProjectReference '../Other/Other.csproj' sets NoWarn without a comment directly above it. {NoWarnRemedy}"),
            new VerificationIssue("Directory.Build.props", $"Line 13: Compile sets NoWarn without a comment directly above it. {NoWarnRemedy}"),
            new VerificationIssue("Directory.Build.props", $"Line 14: PackageReference 'A' sets NoWarn without a comment directly above it. {NoWarnRemedy}"),
        ], "A NoWarn is explained by any comment of 20 characters that ends on the line above it.");
    }

    [Fact]
    public async Task Only_tracked_msbuild_files_are_checked_in_ordinal_path_order()
    {
        // Arrange
        const string UnexplainedNoWarn = "<Project><PropertyGroup><NoWarn>CS1591</NoWarn></PropertyGroup></Project>";
        using var repository = await MsBuildOverrideRepository.Create(
            ("dirs.proj", UnexplainedNoWarn),
            ("app/App.fsproj", UnexplainedNoWarn),
            ("Build.targets", UnexplainedNoWarn),
            ("notes.json", UnexplainedNoWarn),
            ("Directory.Build.rsp", UnexplainedNoWarn));
        repository.WriteText("untracked/Untracked.csproj", UnexplainedNoWarn);

        // Act
        var issues = await MsBuildOverrideVerifier.Verify(repository.RootPath, TestContext.Current.CancellationToken);

        // Assert
        issues.Select(static issue => issue.Path).ToArray().ShouldBe(
            ["Build.targets", "app/App.fsproj", "dirs.proj"],
            "Only tracked *.props, *.targets and *proj files are MSBuild files, and they are reported in ordinal path order.");
    }

    [Fact]
    public async Task A_tracked_msbuild_file_that_cannot_be_parsed_is_reported_instead_of_checked()
    {
        // Arrange
        using var repository = await MsBuildOverrideRepository.Create(
            ("Broken.props", "<Project>"),
            ("Gone.csproj", "<Project />"),
            ("Valid.csproj", "<Project />"));
        File.Delete(Path.Join(repository.RootPath, "Gone.csproj"));

        // Act
        var issues = await MsBuildOverrideVerifier.Verify(repository.RootPath, TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldBe(
        [
            new VerificationIssue("Broken.props", "Is not valid XML."),
            new VerificationIssue("Gone.csproj", "Is missing from the working tree."),
        ], "A file that cannot be parsed has no elements to check, so the reason is the finding.");
    }
}
