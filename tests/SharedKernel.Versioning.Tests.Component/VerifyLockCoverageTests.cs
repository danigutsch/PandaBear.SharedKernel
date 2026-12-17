namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Tests the lock file policy that verify-lock-coverage enforces for every project of a repository.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public static class VerifyLockCoverageTests
{
    [Fact]
    public static async Task Passes_a_repository_whose_exempt_projects_resolve_only_locked_packages()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, ["src/Exempt/Exempt.csproj"]);
        await InventoryFiles.WriteExemptProject(workspace.Root, "src/Exempt");
        await InventoryFiles.WriteAssets(workspace.Root, "src/Exempt", "Shared.Package@1.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "tests/Locked.Tests", "<Project Sdk=\"Microsoft.NET.Sdk.Web\" />");
        await InventoryFiles.WriteLock(workspace.Root, "tests/Locked.Tests", "Shared.Package@1.0.0");

        // Act
        var result = await VersioningCommandLineRunner.Invoke(["verify-lock-coverage", "--repo-root", workspace.Root], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("2 project(s), 1 lock-exempt", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Ignores_projects_that_setup_downloads_into_the_local_tool_folder()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, []);
        await InventoryFiles.WriteProject(workspace.Root, "tests/Locked.Tests", "<Project Sdk=\"Microsoft.NET.Sdk.Web\" />");
        await InventoryFiles.WriteLock(workspace.Root, "tests/Locked.Tests", "Shared.Package@1.0.0");
        await InventoryFiles.WriteProject(workspace.Root, ".local/tool-source/src/Downloaded", "<Project Sdk=\"Microsoft.NET.Sdk\" />");

        // Act
        var result = await VersioningCommandLineRunner.Invoke(["verify-lock-coverage", "--repo-root", workspace.Root], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("1 project(s), 0 lock-exempt", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Fails_naming_the_project_package_and_remedy_when_a_pair_is_uncovered()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, ["src/Exempt/Exempt.csproj"]);
        await InventoryFiles.WriteExemptProject(workspace.Root, "src/Exempt");
        await InventoryFiles.WriteAssets(workspace.Root, "src/Exempt", "Covered.Package@1.0.0", "Drifted.Package@3.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "tests/Locked.Tests", "<Project Sdk=\"Microsoft.NET.Sdk.Web\" />");
        await InventoryFiles.WriteLock(workspace.Root, "tests/Locked.Tests", "Covered.Package@1.0.0", "Drifted.Package@2.0.0");

        // Act
        var result = await VersioningCommandLineRunner.Invoke(["verify-lock-coverage", "--repo-root", workspace.Root], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("src/Exempt/Exempt.csproj: resolves Drifted.Package@3.0.0", StringComparison.Ordinal);
        result.Error.ShouldNotContain("Covered.Package@1.0.0", StringComparison.Ordinal);
        result.Error.ShouldContain("lockExemptProjects", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Fails_with_a_restore_hint_instead_of_passing_when_an_exempt_project_has_no_assets()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, ["src/Exempt/Exempt.csproj"]);
        await InventoryFiles.WriteExemptProject(workspace.Root, "src/Exempt");

        // Act
        var result = await VersioningCommandLineRunner.Invoke(["verify-lock-coverage", "--repo-root", workspace.Root], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("dotnet restore", StringComparison.Ordinal);
        result.Error.ShouldContain("src/Exempt/Exempt.csproj", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Reads_restore_assets_from_the_intermediate_output_of_the_devcontainer()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, ["src/Exempt/Exempt.csproj"]);
        await InventoryFiles.WriteExemptProject(workspace.Root, "src/Exempt");
        await InventoryFiles.WriteAssetsAt(workspace.Root, ".build/obj/Exempt/project.assets.json", "Drifted.Package@3.0.0");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldHaveSingleItem().ShouldContain("Drifted.Package@3.0.0", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Scans_every_project_of_the_repository_not_only_those_under_src()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteProject(workspace.Root, "tools/Unlocked.Tool");
        await InventoryFiles.WriteProject(workspace.Root, "src/Locked");
        await InventoryFiles.WriteLock(workspace.Root, "src/Locked", "Locked.Package@1.0.0");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.ProjectCount.ShouldBe(2);
        report.Issues.ShouldHaveSingleItem().ShouldStartWith("tools/Unlocked.Tool/Unlocked.Tool.csproj: has no packages.lock.json", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Rejects_a_project_that_opts_out_without_being_listed()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteExemptProject(workspace.Root, "src/OptedOut");
        await InventoryFiles.WriteLock(workspace.Root, "src/OptedOut", "Locked.Package@1.0.0");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldHaveSingleItem().ShouldBe("src/OptedOut/OptedOut.csproj: sets RestorePackagesWithLockFile to false but is not listed in lockExemptProjects.");
    }

    [Fact]
    public static async Task Validates_each_exemption_the_list_the_opt_out_and_the_lock_file()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, ["src/B/B.csproj", "src/A/A.csproj", "src/C/C.csproj", "src/Missing/Missing.csproj"]);
        await InventoryFiles.WriteProject(workspace.Root, "src/A");
        await InventoryFiles.WriteProject(workspace.Root, "src/B", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup Condition=\"'$(CI)' == 'true'\"><RestorePackagesWithLockFile>false</RestorePackagesWithLockFile></PropertyGroup></Project>");
        await InventoryFiles.WriteExemptProject(workspace.Root, "src/C");
        await InventoryFiles.WriteLock(workspace.Root, "src/C", "Locked.Package@1.0.0");
        await InventoryFiles.WriteAssets(workspace.Root, "src/A");
        await InventoryFiles.WriteAssets(workspace.Root, "src/B");
        await InventoryFiles.WriteAssets(workspace.Root, "src/C");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldBe(
        [
            "src/Missing/Missing.csproj: is listed in lockExemptProjects but is not a project file of the repository.",
            ".config/sharedkernel-repo.json: lockExemptProjects must be sorted in ordinal order.",
            "src/A/A.csproj: is listed in lockExemptProjects and must set RestorePackagesWithLockFile to false unconditionally in its project file.",
            "src/B/B.csproj: is listed in lockExemptProjects and must set RestorePackagesWithLockFile to false unconditionally in its project file.",
            "src/C/C.csproj: is listed in lockExemptProjects and must not keep a packages.lock.json.",
        ]);
    }

    [Fact]
    public static async Task Rejects_a_retained_library_whose_packages_every_other_lock_covers_but_keeps_executables()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteProject(workspace.Root, "src/Redundant");
        await InventoryFiles.WriteLock(workspace.Root, "src/Redundant", "Shared.Package@1.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "src/Distinct");
        await InventoryFiles.WriteLock(workspace.Root, "src/Distinct", "Shared.Package@1.0.0", "Own.Package@2.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "src/Host", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>");
        await InventoryFiles.WriteLock(workspace.Root, "src/Host", "Shared.Package@1.0.0");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldHaveSingleItem().ShouldStartWith("src/Redundant/Redundant.csproj: its lock file adds nothing", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Requires_every_locked_project_of_a_closure_to_lock_its_runtime_identifiers()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, [], ",\"lockRuntimeIdentifiers\":[{\"project\":\"src/Bundle/Bundle.csproj\",\"runtimeIdentifiers\":[\"linux-x64\"]}]");
        await InventoryFiles.WriteProject(
            workspace.Root,
            "src/Bundle",
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><ProjectReference Include=\"..\\Lib\\Lib.csproj\" /></ItemGroup></Project>");
        await InventoryFiles.WriteLockTargets(workspace.Root, "src/Bundle", ["net10.0", "net10.0/linux-x64"], "Own.Bundle@1.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "src/Lib");
        await InventoryFiles.WriteLockTargets(workspace.Root, "src/Lib", ["net10.0"], "Own.Library@1.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "src/Other");
        await InventoryFiles.WriteLockTargets(workspace.Root, "src/Other", ["net10.0"], "Own.Other@1.0.0");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldHaveSingleItem().ShouldStartWith("src/Lib/Lib.csproj: its lock file has no target for linux-x64", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Reports_a_runtime_identifier_rule_for_a_project_that_does_not_exist()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, [], ",\"lockRuntimeIdentifiers\":[{\"project\":\"src/Gone/Gone.csproj\",\"runtimeIdentifiers\":[\"linux-x64\"]}]");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldHaveSingleItem().ShouldBe("src/Gone/Gone.csproj: is listed in lockRuntimeIdentifiers but is not a project file of the repository.");
    }

    [Fact]
    public static void Rejects_a_blank_or_missing_repository_root()
    {
        // Arrange
        Action blank = () => LockFilePolicy.Verify(" ");
        Action missing = () => LockFilePolicy.Verify(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));

        // Act & Assert
        blank.ShouldThrow<ArgumentException>();
        missing.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public static async Task Limits_the_retained_library_check_to_the_configured_scope()
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, [], ",\"lockRetentionScope\":[\"src/*\"]");
        await InventoryFiles.WriteProject(workspace.Root, "src/Covered");
        await InventoryFiles.WriteLock(workspace.Root, "src/Covered", "Shared.Package@1.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "src/Wide");
        await InventoryFiles.WriteLock(workspace.Root, "src/Wide", "Shared.Package@1.0.0", "Own.Package@2.0.0");
        await InventoryFiles.WriteProject(workspace.Root, "tests/Support");
        await InventoryFiles.WriteLock(workspace.Root, "tests/Support", "Shared.Package@1.0.0");

        // Act
        var report = LockFilePolicy.Verify(workspace.Root);

        // Assert
        report.Issues.ShouldHaveSingleItem().ShouldStartWith("src/Covered/Covered.csproj: its lock file adds nothing", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(",\"lockRuntimeIdentifiers\":[{\"project\":\"src/B.csproj\",\"runtimeIdentifiers\":[]}]", "$.lockRuntimeIdentifiers[0].runtimeIdentifiers")]
    [InlineData(",\"lockRuntimeIdentifiers\":[{\"project\":\"../B.csproj\",\"runtimeIdentifiers\":[\"linux-x64\"]}]", "$.lockRuntimeIdentifiers[0].project")]
    [InlineData(",\"lockRetentionScope\":[\"../*\"]", "$.lockRetentionScope[0]")]
    public static async Task Rejects_an_invalid_policy_section(string extra, string path)
    {
        // Arrange
        using var workspace = new TemporaryReleasePrepDirectory();
        await InventoryFiles.WriteConfig(workspace.Root, [], extra);
        Action verify = () => LockFilePolicy.Verify(workspace.Root);

        // Act
        var exception = verify.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(path, StringComparison.Ordinal);
    }
}
