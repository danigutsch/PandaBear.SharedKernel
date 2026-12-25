using static SharedKernel.Packages.Tests.Unit.InstallerSamples;
using static SharedKernel.Packages.Tests.Unit.PackageFactory;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the shipped package installer: what it classifies, and the exact programs it starts.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class SystemPackageInstallerTests
{
    [Theory]
    [InlineData(PackageManagerKind.Apt, "example-tool", null, PackageChangePrivilege.Elevated)]
    [InlineData(PackageManagerKind.Apt, "example++", null, PackageChangePrivilege.Elevated)]
    [InlineData(PackageManagerKind.Apt, "example", "1:2.0-1", PackageChangePrivilege.Elevated)]
    [InlineData(PackageManagerKind.Apt, "example-", null, PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Apt, "example-", "1.0", PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Apt, "Example", null, PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Snap, "example", null, PackageChangePrivilege.Elevated)]
    [InlineData(PackageManagerKind.Snap, "example", "1.0.0", PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Flatpak, "org.example.App", null, PackageChangePrivilege.Elevated)]
    [InlineData(PackageManagerKind.Flatpak, "example", null, PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Cargo, "example", "1.2.3", PackageChangePrivilege.Unprivileged)]
    [InlineData(PackageManagerKind.Cargo, "example", null, PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Cargo, "example", "1.2", PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Npm, "@example/cli", "1.2.3-rc.1", PackageChangePrivilege.Unprivileged)]
    [InlineData(PackageManagerKind.Npm, "owner/repository", "1.0.0", PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Npm, "example", "file:local.tgz", PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Brew, "example@1.2", null, PackageChangePrivilege.Unprivileged)]
    [InlineData(PackageManagerKind.Brew, "example", "1.2.3", PackageChangePrivilege.Unsupported)]
    [InlineData(PackageManagerKind.Brew, "Example", null, PackageChangePrivilege.Unsupported)]
    public void Only_a_change_that_can_be_installed_safely_is_classified(PackageManagerKind manager, string name, string? version, PackageChangePrivilege expected)
    {
        // Act
        var privilege = SystemPackageInstaller.Classify(manager, Change(name, version));

        // Assert
        privilege.ShouldBe(expected);
    }

    [Fact]
    public void A_checksum_pin_is_supported_only_where_the_artifact_can_be_verified()
    {
        // Arrange
        var pin = PackagePin.Create(Version("1.2.3"), "sha256:" + new string('a', 64)).Value;
        var change = new PackageChange(PackageChangeKind.Install, PackageRequirement.Pinned(Name("example"), pin));

        // Act
        var apt = SystemPackageInstaller.Classify(PackageManagerKind.Apt, change);
        var cargo = SystemPackageInstaller.Classify(PackageManagerKind.Cargo, change);

        // Assert
        apt.ShouldBe(PackageChangePrivilege.Elevated);
        cargo.ShouldBe(PackageChangePrivilege.Unsupported);
    }

    [Theory]
    [InlineData(PackageManagerKind.Snap, "example", null, "/usr/bin/sudo", "-- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive /usr/bin/snap install example")]
    [InlineData(PackageManagerKind.Flatpak, "org.example.App", null, "/usr/bin/sudo", "-- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive /usr/bin/flatpak install --system --noninteractive flathub org.example.App")]
    [InlineData(PackageManagerKind.Npm, "@example/cli", "1.2.3", "/fake/npm", "install --global -- @example/cli@1.2.3")]
    [InlineData(PackageManagerKind.Brew, "example", null, "/fake/brew", "install --formula example")]
    [InlineData(PackageManagerKind.Cargo, "example", "1.2.3", "/fake/cargo-binstall", "-y --disable-strategies compile --maximum-resolution-timeout 60 example@1.2.3")]
    public async Task A_change_runs_one_program_outside_the_callers_directory(
        PackageManagerKind manager, string name, string? version, string executable, string arguments)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var installer = Installer(runner, PackageInstallationPolicy.Default);

        // Act
        var result = await installer.Apply(manager, Change(name, version), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var run = runner.Runs.ShouldHaveSingleItem();
        run.StartInfo.FileName.ShouldBe(executable);
        string.Join(' ', run.StartInfo.ArgumentList).ShouldBe(arguments);
        run.StartInfo.WorkingDirectory.ShouldBe(Home);
        run.StartInfo.UseShellExecute.ShouldBeFalse();
    }

    [Theory]
    [InlineData("example-tool", "-- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive /usr/bin/apt-get --no-remove -y install -- example-tool")]
    [InlineData("example-lean", "-- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive /usr/bin/apt-get --no-remove --no-install-recommends -y install -- example-lean")]
    public async Task Apt_confirms_the_exact_package_name_before_it_elevates(string name, string arguments)
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(new ProcessOutput(0, $"Package: {name}\nVersion: 1.0\n"), new ProcessOutput(0, ""));
        var installer = Installer(runner, new PackageInstallationPolicy(aptWithoutRecommends: [Name("example-lean")]));

        // Act
        var result = await installer.Apply(PackageManagerKind.Apt, Change(name, null), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        runner.Runs[0].StartInfo.FileName.ShouldBe("/usr/bin/apt-cache");
        string.Join(' ', runner.Runs[0].StartInfo.ArgumentList).ShouldBe($"--no-all-versions show -- {name}");
        runner.Runs[1].StartInfo.FileName.ShouldBe("/usr/bin/sudo");
        string.Join(' ', runner.Runs[1].StartInfo.ArgumentList).ShouldBe(arguments);
    }

    [Fact]
    public async Task Apt_installs_nothing_when_the_name_only_matches_as_a_pattern()
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, "Package: exampleXtool\n"));
        var installer = Installer(runner, PackageInstallationPolicy.Default);

        // Act
        var result = await installer.Apply(PackageManagerKind.Apt, Change("example.tool", null), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        runner.Runs.ShouldHaveSingleItem().StartInfo.FileName.ShouldBe("/usr/bin/apt-cache");
    }

    [Fact]
    public async Task A_versioned_apt_package_goes_through_the_verified_bootstrap_under_sudo()
    {
        // Arrange
        var runner = ScriptedProcessRunner.Answering(static run => run.StartInfo.FileName == "/usr/bin/dpkg-query"
            ? new ProcessOutput(0, "")
            : new ProcessOutput(1, "", "refused"));
        var installer = Installer(runner, PackageInstallationPolicy.Default);

        // Act
        var result = await installer.Apply(PackageManagerKind.Apt, Change("example", "1.0"), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        runner.Runs[^1].StartInfo.FileName.ShouldBe("/usr/bin/sudo");
        string.Join(' ', runner.Runs[^1].StartInfo.ArgumentList).ShouldBe("-- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive /usr/bin/apt-get --error-on=any update");
    }

    [Fact]
    public async Task An_unsupported_change_starts_nothing()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder();
        var installer = Installer(runner, PackageInstallationPolicy.Default);

        // Act
        var result = await installer.Apply(PackageManagerKind.Snap, Change("example", "1.0.0"), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_program_and_a_failing_program_are_failures()
    {
        // Arrange
        var missing = new SystemPackageInstaller(new ExecutableMap(static _ => null), ScriptedProcessRunner.InOrder(), PackageInstallationPolicy.Default, Home);
        var failing = Installer(ScriptedProcessRunner.Returning(new ProcessOutput(7, "")), PackageInstallationPolicy.Default);

        // Act
        var notFound = await missing.Apply(PackageManagerKind.Cargo, Change("example", "1.2.3"), TestContext.Current.CancellationToken);
        var exited = await failing.Apply(PackageManagerKind.Snap, Change("example", null), TestContext.Current.CancellationToken);

        // Assert
        notFound.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("cargo-binstall", StringComparison.Ordinal);
        exited.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("7", StringComparison.Ordinal);
    }
}
