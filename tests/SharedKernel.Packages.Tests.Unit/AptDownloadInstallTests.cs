namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that a declared apt package is installed from its pinned file, from a directory that only root can change.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class AptDownloadInstallTests
{
    [LinuxFact]
    public async Task The_verified_private_copy_is_installed_and_a_second_run_downloads_nothing()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload();

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        var elevated = scenario.Host.Elevated;
        const string Copy = FakeUbuntu.PrivateDirectory + "/package.deb";
        var install = elevated.ShouldHaveSingleItem(static command => command.Contains("apt-get", StringComparison.Ordinal));
        install.ShouldBe($"sudo /usr/bin/env DEBIAN_FRONTEND=noninteractive LC_ALL=C /usr/bin/apt-get --assume-yes --no-install-recommends --no-remove install {Copy}");
        var order = elevated.Select(static command => command.Split(' ')[1]).ToList();
        order.IndexOf("/usr/bin/cp").ShouldBeLessThan(order.IndexOf("/usr/bin/sha256sum"));
        order.IndexOf("/usr/bin/sha256sum").ShouldBeLessThan(order.IndexOf("/usr/bin/dpkg-deb"));
        order.IndexOf("/usr/bin/dpkg-deb").ShouldBeLessThan(order.IndexOf("/usr/bin/env"));
        elevated.ShouldContain($"sudo /usr/bin/sha256sum -- {Copy}");
        scenario.Host.ReadFile(Copy).ShouldBeNull("The private directory is removed afterwards.");
        await scenario.Apply();
        scenario.Downloads.Requests.ShouldBe(["tool.deb"]);
    }

    [Fact]
    public async Task A_plan_lists_the_package_and_creates_no_client()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload();

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Packages.ChangeCount.ShouldBe(1);
        scenario.Clients.ShouldBe(0);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Fact]
    public async Task Refused_elevation_downloads_nothing()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload();

        // Act
        var report = await scenario.Apply(allowElevation: false);

        // Assert
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.ElevationDenied);
        scenario.Clients.ShouldBe(0);
    }

    [LinuxFact]
    public async Task Content_that_differs_from_its_pin_reaches_no_program()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload();
        scenario.Downloads.Serve("tool.deb", "another package"u8.ToArray());

        // Act
        var report = await scenario.Apply();

        // Assert
        var change = report.Packages.ShouldHaveSingleItem();
        change.Outcome.ShouldBe(PackageChangeOutcome.Failed);
        change.Detail.ShouldNotBeNull().ShouldContain("does not match its pinned digest", StringComparison.Ordinal);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("other\t1.2.3-1\tamd64")]
    [InlineData("tool\t1.2.4-1\tamd64")]
    [InlineData("tool\t1.2.3-1\tarm64")]
    public async Task A_package_field_that_differs_from_the_declaration_installs_nothing(string fields)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload();
        scenario.Host.DebFields = fields;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.ShouldHaveSingleItem().Detail.ShouldNotBeNull().ShouldContain("does not match its locked package name, version and architecture", StringComparison.Ordinal);
        scenario.Host.Elevated.ShouldNotContain(static command => command.Contains("apt-get", StringComparison.Ordinal));
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_failed_request_is_a_failed_change()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload();
        scenario.Downloads.Fail("tool.deb", new HttpRequestException("synthetic network failure"));

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.ShouldHaveSingleItem().Detail.ShouldNotBeNull().ShouldContain("synthetic network failure", StringComparison.Ordinal);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_host_of_another_architecture_has_no_file()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload("arm64");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.ShouldHaveSingleItem().Detail.ShouldBe("No download of tool=1.2.3-1 is declared for the architecture amd64.");
        scenario.Clients.ShouldBe(0);
    }

    [LinuxFact]
    public async Task A_file_for_every_architecture_is_installed()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithDownload("all");
        scenario.Host.DebFields = "tool\t1.2.3-1\tall";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
    }
}
