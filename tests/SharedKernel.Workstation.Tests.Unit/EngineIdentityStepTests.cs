using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="EngineIdentityStep"/> publishes the files of an identity, and what it refuses to touch.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class EngineIdentityStepTests
{
    private const string Active = EngineHome.Active;
    private const string Transaction = EngineHome.Transaction;

    private readonly EngineIdentity _identity = EngineCertificates.Identity(EngineRole.Server);

    [LinuxFact]
    public async Task A_plan_creates_nothing()
    {
        // Arrange
        using HomeScenario home = new();

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(_identity, home.Home));

        // Assert
        observation.Descriptions().ShouldBe([$"install the engine identity in {home.PathOf(Active)}; a running engine keeps the previous one until engine apply restarts it"]);
        Directory.EnumerateFileSystemEntries(home.Home).ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_apply_installs_files_that_only_the_account_can_use()
    {
        // Arrange
        using HomeScenario home = new();

        // Act
        var report = await StepRun.Apply(new EngineIdentityStep(_identity, home.Home));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        home.ModeOf(Active).ShouldBe(HomeFileModes.OwnerOnlyDirectory);
        home.ModeOf($"{Active}/server-key.pem").ShouldBe(HomeFileModes.OwnerOnly);
        home.Installed($"{Active}/server-key.pem").ShouldBe(_identity.Files["server-key.pem"]);
        Directory.EnumerateFileSystemEntries(home.PathOf(Transaction)).ShouldBe([home.PathOf($"{Transaction}/lock")]);
    }

    [LinuxTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_identity_replaces_all_files_and_drops_the_record_of_the_old_one(bool canExchange)
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        home.WithInstalled($"{Active}/activated.sha256", "old", HomeFileModes.OwnerOnly);
        var renewed = EngineCertificates.Identity(EngineRole.Server);
        EngineIdentityStep step = new(renewed, home.Home)
        {
            OpenStore = (role, root) => canExchange ? new EngineIdentityStore(role, root) : new EngineIdentityStore(role, root) { Exchange = static (_, _) => false },
        };

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        home.Installed($"{Active}/server.pem").ShouldBe(renewed.Files["server.pem"]);
        File.Exists(home.PathOf($"{Active}/activated.sha256")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_publication_that_fails_halfway_keeps_the_old_identity_and_a_retry_completes()
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        var renewed = EngineCertificates.Identity(EngineRole.Server);
        EngineIdentityStep failing = new(renewed, home.Home) { OpenStore = EngineHome.FullDisk };

        // Act
        var failed = await StepRun.Apply(failing);
        var kept = home.Installed($"{Active}/server.pem");
        var retried = await StepRun.Apply(new EngineIdentityStep(renewed, home.Home));

        // Assert
        failed.Failure().ShouldBe("error: The disk is full.");
        kept.ShouldBe(_identity.Files["server.pem"]);
        retried.IsComplete.ShouldBeTrue(retried.Failure());
        home.Installed($"{Active}/server.pem").ShouldBe(renewed.Files["server.pem"]);
    }

    [LinuxTheory]
    [InlineData("nothing")]
    [InlineData("renewed")]
    [InlineData("third")]
    public async Task An_interrupted_replacement_is_completed_whatever_is_active(string active)
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        var renewed = EngineCertificates.Identity(EngineRole.Server);
        home.Interrupt(active switch
        {
            "nothing" => null,
            "renewed" => renewed,
            _ => EngineCertificates.Identity(EngineRole.Server),
        });

        // Act
        var report = await StepRun.Apply(new EngineIdentityStep(renewed, home.Home));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        home.Installed($"{Active}/server.pem").ShouldBe(renewed.Files["server.pem"]);
        Directory.EnumerateFileSystemEntries(home.PathOf(Transaction)).ShouldBe([home.PathOf($"{Transaction}/lock")]);
    }

    [LinuxFact]
    public async Task Another_run_with_the_lock_blocks_the_step()
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        using var lease = new EngineIdentityStore(EngineRole.Server, home.Home).Acquire(create: true);

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(_identity, home.Home));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [LinuxTheory]
    [InlineData(Active + "/owner.txt")]
    [InlineData(Transaction + "/owner.txt")]
    public async Task A_file_of_someone_else_stops_the_step_and_stays(string path)
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        home.WithInstalled(path, "keep me", HomeFileModes.OwnerOnly);

        // Act
        var report = await StepRun.Apply(new EngineIdentityStep(EngineCertificates.Identity(EngineRole.Server), home.Home));

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe($"{home.PathOf(path)} is not a file of an engine identity. Check it and remove it first.");
        home.Installed(path).ShouldBe("keep me");
    }

    [LinuxTheory]
    [InlineData("server-key.pem", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
    [InlineData("server.pem", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite)]
    [InlineData("", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupExecute)]
    public async Task Permissions_for_other_accounts_block_the_step(string name, UnixFileMode mode)
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        File.SetUnixFileMode(home.PathOf(Path.Join(Active, name)), mode);

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(_identity, home.Home));

        // Assert
        observation.Reason.ShouldContain("must give no other account access", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_key_that_is_a_link_blocks_the_step()
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        var key = home.PathOf($"{Active}/server-key.pem");
        File.Move(key, home.PathOf("key.pem"));
        File.CreateSymbolicLink(key, home.PathOf("key.pem"));

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(_identity, home.Home));

        // Assert
        observation.Reason.ShouldContain("must not be a link", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_replacement_directory_that_is_a_link_blocks_the_step_and_its_target_stays()
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        var target = Directory.CreateDirectory(home.PathOf("elsewhere"), HomeFileModes.OwnerOnlyDirectory).FullName;
        Directory.CreateSymbolicLink(home.PathOf($"{Transaction}/pending"), target);

        // Act
        var report = await StepRun.Apply(new EngineIdentityStep(EngineCertificates.Identity(EngineRole.Server), home.Home));

        // Assert
        report.IsBlocked.ShouldBeTrue();
        Directory.Exists(target).ShouldBeTrue();
    }

    [LinuxTheory]
    [InlineData(HomeFileModes.OwnerOnlyDirectory, true)]
    [InlineData(HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute, false)]
    public async Task A_parent_that_others_can_write_is_accepted_only_below_a_closed_home_directory(UnixFileMode homeMode, bool isAccepted)
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf(".config"));
        File.SetUnixFileMode(home.PathOf(".config"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute);
        File.SetUnixFileMode(home.Home, homeMode);

        // Act
        var report = await StepRun.Apply(new EngineIdentityStep(_identity, home.Home));

        // Assert
        report.IsComplete.ShouldBe(isAccepted);
    }

    [LinuxFact]
    public async Task A_home_directory_that_does_not_exist_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(_identity, home.PathOf("missing")));

        // Assert
        observation.Reason.ShouldBe($"{home.PathOf("missing")} does not exist.");
    }

    [LinuxFact]
    public async Task A_file_above_the_size_limit_blocks_the_step()
    {
        // Arrange
        using var home = EngineHome.With(_identity);
        home.WithInstalled($"{Active}/ca.pem", new string('a', (64 * 1024) + 1), HomeFileModes.OwnerOnly);

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(_identity, home.Home));

        // Assert
        observation.Reason.ShouldBe("ca.pem is larger than 64 KiB.");
    }
}
