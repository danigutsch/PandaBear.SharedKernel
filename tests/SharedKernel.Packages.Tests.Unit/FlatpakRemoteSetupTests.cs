namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that declared Flatpak remotes are added and existing ones are never changed.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class FlatpakRemoteSetupTests
{
    private const string Add = "add the Flatpak remote apps from https://apps.example.com/repo/apps.flatpakrepo";

    [Fact]
    public async Task An_absent_remote_is_added_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote();
        scenario.Host.SetProgram("flatpak");
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending(Add);
        report.ShouldBeComplete();
        scenario.Host.Elevated.ShouldBe(["sudo /usr/bin/flatpak remote-add --system -- apps https://apps.example.com/repo/apps.flatpakrepo"]);
        var second = await scenario.Apply();
        second.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("apps\thttps://other.example.com/repo/\t", "exists with another address")]
    [InlineData("apps\thttps://apps.example.com/repo/\tdisabled", "is disabled")]
    [InlineData("apps\thttps://apps.example.com/repo/\tno-gpg-verify", "without signature verification")]
    [InlineData("apps", "printed no address")]
    public async Task A_different_remote_of_that_name_is_a_problem_and_blocks_its_applications(string existing, string expected)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote("""{"flatpak":["org.example.App"]}""");
        scenario.Host.SetProgram("flatpak");
        scenario.Host.Remotes.Add(existing);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Remaining.Problems.ShouldHaveSingleItem().Message.ShouldContain(expected, StringComparison.Ordinal);
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Failed);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("apps\thttps://other.example.com/repo/\t", "exists with another address")]
    [InlineData("apps\thttps://apps.example.com/repo/\tdisabled,no-gpg-verify", "without signature verification")]
    [InlineData("other\thttps://apps.example.com/repo/\t", "is not listed")]
    public async Task An_added_remote_that_is_not_as_declared_fails_and_blocks_its_applications(string added, string expected)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote("""{"flatpak":["org.example.App"]}""");
        scenario.Host.SetProgram("flatpak");
        scenario.Host.AddedRemote = added;

        // Act
        var report = await scenario.Apply();

        // Assert
        var step = report.Steps.ShouldHaveSingleItem();
        step.Outcome.ShouldBe(PackageChangeOutcome.Failed);
        step.Detail.ShouldNotBeNull().ShouldContain(expected, StringComparison.Ordinal);
        report.Packages.ShouldHaveSingleItem().Detail.ShouldBe("not attempted, because the flatpak sources are not as declared.");
        scenario.Host.Elevated.ShouldNotContain(static command => command.Contains("flatpak install", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_pinned_description_is_added_from_a_verified_private_copy()
    {
        // Arrange
        var content = "[Flatpak Repo]\n"u8.ToArray();
        using var scenario = PackageSetupScenario.WithRemote(members: $",\"sha256\":\"{ExternalSamples.Sha256(content)}\"");
        scenario.Host.SetProgram("flatpak");
        scenario.Downloads.Serve("repo/apps.flatpakrepo", content);
        var plan = await scenario.Plan();
        var clients = scenario.Clients;

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending(Add);
        clients.ShouldBe(0, "A plan downloads nothing.");
        report.ShouldBeComplete();
        scenario.Host.Elevated.ShouldContain($"sudo /usr/bin/flatpak remote-add --system -- apps {FakeUbuntu.PrivateDirectory}/apps.flatpakrepo");
        scenario.Host.AddedFiles.ShouldBe(["[Flatpak Repo]\n"]);
        scenario.Host.ReadFile(FakeUbuntu.PrivateDirectory + "/apps.flatpakrepo").ShouldBeNull();
    }

    [LinuxTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_pinned_description_that_changed_adds_no_remote(bool afterDownload)
    {
        // Arrange
        var content = "[Flatpak Repo]\n"u8.ToArray();
        using var scenario = PackageSetupScenario.WithRemote(members: $",\"sha256\":\"{ExternalSamples.Sha256(content)}\"");
        scenario.Host.SetProgram("flatpak");
        scenario.Downloads.Serve("repo/apps.flatpakrepo", afterDownload ? content : "changed"u8.ToArray());
        scenario.Host.BeforeCopy = static staged => File.WriteAllText(staged[0], "changed");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Failed);
        scenario.Host.Elevated.ShouldNotContain(static command => command.Contains("remote-add", StringComparison.Ordinal));
        scenario.Host.Remotes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declared_repository_address_replaces_the_derived_one()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote(members: ",\"repositoryUrl\":\"https://cdn.example.com/apps\"");
        scenario.Host.SetProgram("flatpak");
        scenario.Host.Remotes.Add("apps\thttps://cdn.example.com/apps/\t");

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeSettled();
    }

    [Fact]
    public async Task Without_flatpak_the_remote_is_pending_and_adding_it_fails()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote();
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending(Add);
        report.Steps.ShouldHaveSingleItem().Detail.ShouldBe("/usr/bin/flatpak is not installed.");
        report.IsComplete.ShouldBeFalse();
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, PackageChangeOutcome.ElevationDenied)]
    [InlineData(true, PackageChangeOutcome.Failed)]
    public async Task A_refused_or_failed_addition_stays_pending(bool allowElevation, PackageChangeOutcome expected)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote();
        scenario.Host.SetProgram("flatpak");
        scenario.Host.Failing = "remote-add";

        // Act
        var report = await scenario.Apply(allowElevation);

        // Assert
        report.Steps.ShouldHaveSingleItem().Outcome.ShouldBe(expected);
        report.Remaining.ShouldHavePending(Add);
    }

    [Fact]
    public async Task Unreadable_remotes_are_a_problem_and_nothing_is_added()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithRemote();
        scenario.Host.SetProgram("flatpak");
        scenario.Host.Failing = "flatpak remotes";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.ShouldBeEmpty();
        report.Remaining.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Remotes);
        scenario.Host.Elevated.ShouldBeEmpty();
    }
}
