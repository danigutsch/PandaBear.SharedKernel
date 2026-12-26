namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the last elevated phase of a setup run, which installs the pinned Nix release and enables its daemon and features.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class NixDaemonSetupTests
{
    private const string InstallStep = "install Nix 1.2.3 in multi-user daemon mode and enable nix-command, flakes";
    private const string ResumeStep = "finish the interrupted Nix installation with the configuration saved at " + NixScenario.Saved;
    private const string EnableSocket = "enable --now nix-daemon.socket";
    private const string AppendFeatures = "append to /etc/nix/nix.conf: extra-experimental-features = nix-command flakes";
    private const string Prerequisite = """ "packages":{},"prerequisites":{"apt":["example-tool"]}""";
    private const string AppendGroup = "append to " + NixScenario.Saved + ": build-users-group = nixbld";

    [Fact]
    public async Task The_plan_lists_one_elevated_installation_and_changes_nothing()
    {
        // Arrange
        using var scenario = new NixScenario();

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldHavePending(InstallStep);
        var step = plan.Steps.ShouldHaveSingleItem();
        step.Phase.ShouldBe(PackageSetupPhase.Nix);
        step.Privilege.ShouldBe(PackageChangePrivilege.Elevated);
        scenario.Host.Changes.ShouldBeEmpty();
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
        scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_installs_the_release_and_a_second_run_has_nothing_to_do()
    {
        // Arrange
        using var scenario = new NixScenario();

        // Act
        var first = await scenario.Apply();
        var changes = scenario.Host.Changes.ToArray();
        var second = await scenario.Apply();

        // Assert
        first.ShouldBeComplete();
        changes.ShouldBe(["tar", "installer --daemon --yes", EnableSocket, AppendFeatures]);
        second.ShouldBeComplete();
        second.Steps.Count.ShouldBe(0);
        scenario.Host.Changes.Count.ShouldBe(changes.Length);
        scenario.Downloads.Requests.ShouldBe([NixScenario.Archive]);
        scenario.Host.LockDuringInstall.ShouldBe("/run/lock/sharedkernel-nix-install");
        scenario.Host.Find("/run/lock/sharedkernel-nix-install").ShouldBeNull();
    }

    [Fact]
    public async Task Without_approval_the_installation_is_refused()
    {
        // Arrange
        using var scenario = new NixScenario();

        // Act
        var report = await scenario.Apply(allowElevation: false);

        // Assert
        report.Steps.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.ElevationDenied);
        report.Remaining.ShouldHavePending(InstallStep);
        scenario.Host.Changes.ShouldBeEmpty();
        scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sudo_forgets_its_credentials_after_the_last_elevated_program()
    {
        // Arrange
        using var scenario = new NixScenario();

        // Act
        await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        commands.IndexOf("sudo -k").ShouldBeGreaterThan(commands.FindLastIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal)));
        commands.Count(static command => command == "sudo -k").ShouldBe(1);
    }

    [Fact]
    public async Task Nix_is_installed_and_sudo_forgets_its_credentials_once_before_any_installer_of_the_account()
    {
        // Arrange
        using var scenario = new NixScenario(others: """ "packages":{"cargo":["example=1.2.3"]},"prerequisites":{"apt":["example-tool"]}""");

        // Act
        await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        var forget = commands.IndexOf("sudo -k");
        commands.Count(static command => command == "sudo -k").ShouldBe(1, string.Join('\n', commands));
        commands.FindIndex(static command => command.Contains("--daemon --yes", StringComparison.Ordinal)).ShouldBeInRange(0, forget);
        commands.FindLastIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal)).ShouldBeLessThan(forget);
        commands.FindIndex(static command => command.StartsWith("/fake/", StringComparison.Ordinal)).ShouldBeGreaterThan(forget, "No program that the account can change runs while sudo remembers the password.");
        commands.ShouldContain(static command => command.StartsWith("/fake/cargo-binstall", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_run_canceled_during_the_installer_still_makes_sudo_forget_its_credentials()
    {
        // Arrange
        using var scenario = new NixScenario();
        using var cancellation = new CancellationTokenSource();
        scenario.Host.DuringInstall = cancellation.Cancel;
        Func<Task> apply = async () => await scenario.ApplyUntil(cancellation.Token);

        // Act
        var exception = await apply.ShouldThrow<OperationCanceledException>();

        // Assert
        exception.CancellationToken.ShouldBe(cancellation.Token);
        scenario.Host.Commands[^1].ShouldBe("sudo -k");
        scenario.Host.Find("/run/lock/sharedkernel-nix-install").ShouldBeNull();
    }

    [Fact]
    public async Task A_canceled_run_whose_cleanup_fails_still_reports_credentials_that_sudo_does_not_forget()
    {
        // Arrange
        using var scenario = new NixScenario();
        using var cancellation = new CancellationTokenSource();
        scenario.Host.DuringInstall = () =>
        {
            // WHY: The missing lock makes its removal fail, and that failure replaces the cancellation.
            scenario.Host.Remove("/run/lock/sharedkernel-nix-install");
            cancellation.Cancel();
        };
        scenario.Host.Failing = "sudo -k";
        Func<Task> apply = async () => await scenario.ApplyUntil(cancellation.Token);

        // Act
        var exception = await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("sudo failed with exit code 1", StringComparison.Ordinal);
        exception.Message.ShouldContain("Run sudo -k", StringComparison.Ordinal);
        exception.InnerException.ShouldBeOfType<OperationCanceledException>();
    }

    [Fact]
    public async Task A_feature_that_the_installed_nix_does_not_know_is_appended_once_and_then_named()
    {
        // Arrange
        using var scenario = NixScenario.Installed("");
        scenario.Host.UnknownFeature = "flakes";

        // Act
        var first = await scenario.Apply();
        var configuration = scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content;
        var second = await scenario.Apply();

        // Assert
        first.IsComplete.ShouldBeFalse();
        scenario.Host.Changes.ShouldBe([AppendFeatures]);
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe(configuration);
        second.ShouldHaveFailedStep("flakes: declared but not in effect");
    }

    [Fact]
    public async Task Features_that_are_in_effect_are_not_appended_again()
    {
        // Arrange
        using var scenario = NixScenario.Installed("");

        // Act
        var first = await scenario.Apply();
        var second = await scenario.Apply();

        // Assert
        first.ShouldBeComplete();
        second.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe([AppendFeatures]);
    }

    [Theory]
    [InlineData("/nix")]
    [InlineData(NixScenario.Saved)]
    public async Task An_installation_that_another_program_began_during_the_run_stops_the_installer(string created)
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom);
        scenario.Host.AfterUnpack = () => scenario.Host.SetFile(created, "", created == "/nix" ? "41ed" : "81a4");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("Another Nix installation began during this run.");
        scenario.Host.InstallerRun.ShouldBeNull();
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
        scenario.Host.Find("/run/lock/sharedkernel-nix-install").ShouldBeNull();
    }

    [Fact]
    public async Task A_held_lock_stops_the_installation_before_the_configuration_moves()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom);
        scenario.Host.SetDirectory("/run/lock/sharedkernel-nix-install");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("remove the empty directory /run/lock/sharedkernel-nix-install");
        scenario.Host.InstallerRun.ShouldBeNull();
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
        scenario.Host.Find("/run/lock/sharedkernel-nix-install").ShouldNotBeNull("Another run owns the lock.");
    }

    [SymbolicLinkFact]
    public async Task A_linked_archive_directory_is_refused_without_a_download()
    {
        // Arrange
        using var scenario = new NixScenario(""" "archiveDirectory":"linked" """);
        scenario.LinkArchiveDirectory("linked");
        Func<Task> apply = async () => _ = await scenario.Apply();

        // Act
        var exception = await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Symbolic links are not followed", StringComparison.Ordinal);
        scenario.Host.Commands.ShouldBeEmpty();
        scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Credentials_that_sudo_keeps_after_the_installation_fail_the_run()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.Failing = "sudo -k";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("sudo failed with exit code 1");
        report.Remaining.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Elevation);
    }

    [Fact]
    public async Task An_archive_with_another_digest_is_never_unpacked()
    {
        // Arrange
        using var scenario = new NixScenario(archiveSha256: new string('1', 64));

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("does not match its pinned digest");
        scenario.Host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_installer_with_another_digest_is_never_started()
    {
        // Arrange
        using var scenario = new NixScenario(installerSha256: new string('2', 64));

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("installerSha256");
        scenario.Host.Changes.ShouldBe(["tar"]);
    }

    [Fact]
    public async Task An_archive_in_the_declared_directory_replaces_the_download()
    {
        // Arrange
        using var scenario = new NixScenario(""" "archiveDirectory":".cache/nix" """);
        scenario.WriteRepositoryFile(".cache/nix/nix-1.2.3-x86_64-linux.tar.xz");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_changed_archive_in_the_declared_directory_is_refused_without_a_download()
    {
        // Arrange
        using var scenario = new NixScenario(""" "archiveDirectory":".cache/nix" """);
        scenario.WriteRepositoryFile(".cache/nix/nix-1.2.3-x86_64-linux.tar.xz", "changed"u8.ToArray());

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep(".cache/nix/nix-1.2.3-x86_64-linux.tar.xz");
        scenario.Host.Changes.ShouldBeEmpty();
        scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_that_the_declared_directory_lacks_is_downloaded()
    {
        // Arrange
        using var scenario = new NixScenario(""" "archiveDirectory":".cache/nix" """);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Downloads.Requests.ShouldBe([NixScenario.Archive]);
    }

    [Fact]
    public async Task The_installer_gets_the_terminal_and_only_a_fixed_environment()
    {
        // Arrange
        using var scenario = new NixScenario();

        // Act
        await scenario.Apply();

        // Assert
        var run = scenario.Host.InstallerRun.ShouldNotBeNull();
        run.FileName.ShouldBe("/bin/sh");
        run.RedirectStandardOutput.ShouldBeFalse();
        run.RedirectStandardError.ShouldBeFalse();
        run.RedirectStandardInput.ShouldBeFalse();
        run.WorkingDirectory.ShouldBe(scenario.Home);
        run.Environment["PATH"].ShouldBe("/usr/sbin:/usr/bin:/sbin:/bin");
        run.Environment.Keys.Except(["HOME", "USER", "LOGNAME", "TERM", "PATH", "LC_ALL"]).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_search_path_of_the_caller_does_not_select_the_decoder_of_the_archive()
    {
        // Arrange
        using var scenario = new NixScenario();

        // Act
        await scenario.Apply();

        // Assert
        var run = scenario.Host.TarRun.ShouldNotBeNull();
        run.FileName.ShouldBe("/usr/bin/tar");
        run.Environment["PATH"].ShouldBe("/usr/sbin:/usr/bin:/sbin:/bin", "tar starts xz from PATH.");
        run.Environment.Keys.Except(["HOME", "USER", "LOGNAME", "TERM", "PATH", "LC_ALL"]).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_path_is_recognized_when_more_text_follows_the_reason()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.MissingMessage = "No such file or directory (os error 2)";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldHavePending(InstallStep);
    }

    [Fact]
    public async Task An_existing_configuration_survives_the_installer_with_its_owner_and_mode()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom, "81a0");
        var original = scenario.Host.Find(FakeNixHost.Configuration);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe(["tar", "installer --daemon --yes --nix-extra-conf-file", AppendGroup, EnableSocket, AppendFeatures]);
        scenario.Host.SavedDuringInstall.ShouldBe(NixScenario.Custom);
        var kept = scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull();
        ReferenceEquals(kept, original).ShouldBeTrue("The file itself moves back, so its owner, mode, and access list stay.");
        kept.Content.ShouldBe(NixScenario.Custom + "\nbuild-users-group = nixbld\n\nextra-experimental-features = nix-command flakes\n");
        scenario.Host.Find(NixScenario.Saved).ShouldBeNull();
    }

    [Fact]
    public async Task An_installer_that_fails_before_the_store_exists_leaves_the_original_configuration()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom);
        scenario.Host.InstallerFails = true;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("The Nix installer failed with exit code 1.");
        report.Remaining.ShouldHavePending(InstallStep);
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
        scenario.Host.Find(NixScenario.Saved).ShouldBeNull();
        scenario.Host.Find("/run/lock/sharedkernel-nix-install").ShouldBeNull();
    }

    [Fact]
    public async Task An_installer_that_fails_after_the_store_exists_keeps_the_saved_configuration()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom);
        scenario.Host.InstallerFails = true;
        scenario.Host.StoreBeforeFailure = true;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("The Nix installer failed with exit code 1.");
        report.Remaining.ShouldHavePending(ResumeStep);
        scenario.Host.Find(NixScenario.Saved).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
    }

    [Theory]
    [InlineData(NixScenario.Custom, true)]
    [InlineData(NixScenario.Custom + "\nbuild-users-group = nixbld\n", false)]
    public async Task An_installation_interrupted_after_the_installer_is_finished_once(string saved, bool appendsGroup)
    {
        // Arrange
        using var scenario = NixScenario.InterruptedAfterInstaller(saved);
        var original = scenario.Host.Find(NixScenario.Saved);

        // Act
        var plan = await scenario.Plan();
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending(ResumeStep);
        report.ShouldBeComplete();
        string[] expected = appendsGroup ? [AppendGroup, EnableSocket, AppendFeatures] : [EnableSocket, AppendFeatures];
        scenario.Host.Changes.ShouldBe(expected);
        var kept = scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull();
        ReferenceEquals(kept, original).ShouldBeTrue();
        kept.Content.Split('\n').Count(static line => line == "build-users-group = nixbld").ShouldBe(1);
        scenario.Host.Find(NixScenario.Saved).ShouldBeNull();
    }

    [Fact]
    public async Task An_installation_interrupted_before_the_installer_restores_the_configuration_and_installs()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(NixScenario.Saved, NixScenario.Custom);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe(["tar", "installer --daemon --yes --nix-extra-conf-file", AppendGroup, EnableSocket, AppendFeatures]);
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldStartWith(NixScenario.Custom, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_lock_stops_the_recovery_and_names_the_directory()
    {
        // Arrange
        using var scenario = NixScenario.InterruptedAfterInstaller();
        scenario.Host.SetDirectory("/run/lock/sharedkernel-nix-install");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("remove the empty directory /run/lock/sharedkernel-nix-install");
        scenario.Host.Find("/run/lock/sharedkernel-nix-install").ShouldNotBeNull("Another run owns the lock.");
        scenario.Host.Find(NixScenario.Saved).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_missing_socket_unit_keeps_the_saved_configuration()
    {
        // Arrange
        using var scenario = NixScenario.InterruptedAfterInstaller();
        scenario.Host.SocketState = "not-found";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("systemd does not know nix-daemon.socket");
        scenario.Host.Find(NixScenario.Saved).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
    }

    [Fact]
    public async Task A_group_that_does_not_take_effect_keeps_the_saved_configuration()
    {
        // Arrange
        using var scenario = NixScenario.InterruptedAfterInstaller();
        scenario.Host.EffectiveGroup = "other";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("does not set build-users-group to nixbld");
        scenario.Host.Find(NixScenario.Saved).ShouldNotBeNull();
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe(NixScenario.InstallerConfiguration);
    }

    [Fact]
    public async Task A_configuration_that_changed_during_an_interrupted_installation_is_never_replaced()
    {
        // Arrange
        using var scenario = NixScenario.InterruptedAfterInstaller();
        scenario.Host.SetFile(FakeNixHost.Configuration, "# another configuration");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep(NixScenario.Saved);
        scenario.Host.Changes.ShouldBeEmpty();
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe("# another configuration");
        scenario.Host.Find(NixScenario.Saved).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
    }

    [Fact]
    public async Task The_state_name_selects_the_saved_configuration_and_the_lock()
    {
        // Arrange
        using var scenario = new NixScenario(""" "stateName":"example" """);
        const string Saved = "/etc/nix/nix.conf.example-before-install";
        scenario.Host.InstallNix();
        scenario.Host.SetFile(Saved, NixScenario.Custom);
        scenario.Host.SetFile(FakeNixHost.Configuration, $"include {Saved}\nbuild-users-group = nixbld\n");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Find(Saved).ShouldBeNull();
        scenario.Host.Commands.ShouldContain("sudo /usr/bin/mkdir -m 0700 -- /run/lock/example-nix-install");
    }

    [Theory]
    [InlineData(FakeNixHost.Configuration, "81a4", "1001")]
    [InlineData(FakeNixHost.Configuration, "81b6", "0")]
    [InlineData(FakeNixHost.Configuration, "11a4", "0")]
    [InlineData(FakeNixHost.Configuration, "a1ff", "0")]
    [InlineData("/etc/nix", "41fd", "0")]
    [InlineData("/etc", "41ed", "1001")]
    [InlineData("/etc", "41ff", "0")]
    [InlineData(NixScenario.Saved, "81a4", "1001")]
    [InlineData(NixScenario.Saved, "81b4", "0")]
    public async Task A_configuration_that_others_can_change_stops_everything(string path, string mode, string owner)
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom);
        scenario.Host.SetFile(path, NixScenario.Custom, mode, owner);

        // Act
        var plan = await scenario.Plan();
        var report = await scenario.Apply();

        // Assert
        plan.ShouldBeBlocked(path + " must be a ");
        report.Remaining.ShouldBeBlocked(path + " must be a ");
        scenario.Host.Changes.ShouldBeEmpty();
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(FakeNixHost.Configuration)]
    [InlineData(NixScenario.Saved)]
    [InlineData("/etc/nix")]
    public async Task A_configuration_that_the_account_cannot_read_stops_everything(string denied)
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetFile(denied == NixScenario.Saved ? denied : FakeNixHost.Configuration, NixScenario.Custom, "8180");
        scenario.Host.Denied = denied;

        // Act
        var plan = await scenario.Plan();
        var report = await scenario.Apply();

        // Assert
        plan.ShouldBeBlocked($"access to {denied}");
        report.Remaining.ShouldBeBlocked($"access to {denied}");
        scenario.Host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_path_that_cannot_be_read_is_not_taken_for_a_missing_one()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.Unreadable = "/nix";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeBlocked("/nix cannot be read: ");
    }

    [Fact]
    public async Task A_host_without_systemd_is_refused()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.Remove("/run/systemd/system");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.ShouldBeBlocked("needs systemd");
        scenario.Host.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("linux-arm64")]
    [InlineData("osx-arm64")]
    [InlineData("win-x64")]
    public async Task Another_platform_is_refused_before_anything_runs(string platform)
    {
        // Arrange
        using var scenario = new NixScenario { Platform = platform };

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeBlocked($"is only for linux-x64, and this host is {platform}");
        scenario.Host.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_store_without_a_usable_program_is_refused()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.SetDirectory("/nix");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.ShouldBeBlocked("/nix exists, but it has no usable nix program.");
        scenario.Host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_installed_nix_gets_only_the_missing_features()
    {
        // Arrange
        using var scenario = NixScenario.Installed(NixScenario.Custom);

        // Act
        var plan = await scenario.Plan();
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending("enable nix-command, flakes in /etc/nix/nix.conf");
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe([AppendFeatures]);
        scenario.Host.NixRun.ShouldNotBeNull().Environment["NIX_USER_CONF_FILES"].ShouldBe("/dev/null", "The configuration of the account does not count.");
    }

    [Fact]
    public async Task A_disabled_nix_command_counts_as_a_missing_feature()
    {
        // Arrange
        using var scenario = NixScenario.Installed("");
        scenario.Host.CommandDisabled = true;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe([AppendFeatures]);
    }

    [Fact]
    public async Task Features_that_are_declared_without_nix_command_can_be_read()
    {
        // Arrange
        using var scenario = new NixScenario(""" "experimentalFeatures":["flakes"]""");
        scenario.Host.CommandDisabled = true;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldContain("append to /etc/nix/nix.conf: extra-experimental-features = flakes");
    }

    [Fact]
    public async Task Without_declared_features_the_configuration_stays_as_the_installer_wrote_it()
    {
        // Arrange
        using var scenario = new NixScenario("");

        // Act
        var plan = await scenario.Plan();
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending("install Nix 1.2.3 in multi-user daemon mode");
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe(["tar", "installer --daemon --yes", EnableSocket]);
    }

    [Fact]
    public async Task A_missing_configuration_directory_is_created_for_the_features()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.InstallNix();
        scenario.Host.StartDaemon();
        scenario.Host.Remove("/etc/nix");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Commands.ShouldContain("sudo /usr/bin/install --directory --mode=0755 -- /etc/nix");
    }

    [Fact]
    public async Task A_socket_that_cannot_be_enabled_leaves_the_configuration_alone()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.InstallNix();
        scenario.Host.SetFile(FakeNixHost.Configuration, NixScenario.Custom);
        scenario.Host.Failing = "systemctl enable";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.Select(static step => step.Outcome).ShouldBe([PackageChangeOutcome.Failed, PackageChangeOutcome.Failed]);
        report.Steps[1].Detail.ShouldBe("not attempted, because the Nix daemon is not active.");
        scenario.Host.Find(FakeNixHost.Configuration).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
    }

    [Fact]
    public async Task A_daemon_that_does_not_answer_is_a_problem()
    {
        // Arrange
        using var scenario = NixScenario.Installed("experimental-features = nix-command flakes\n");
        scenario.Host.Failing = "store ping";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeBlocked("the nix program cannot reach the Nix daemon.");
    }

    [Fact]
    public async Task A_nix_program_on_the_path_counts_as_installed_and_never_runs_while_sudo_remembers_the_password()
    {
        // Arrange
        using var scenario = new NixScenario { NixOnPath = "/opt/example/nix" };

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Changes.ShouldBe([EnableSocket, AppendFeatures]);
        var commands = scenario.Host.Commands.ToList();
        var first = commands.FindIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal));
        var forget = commands.IndexOf("sudo -k");
        commands[first..forget].ShouldNotContain(static command => command.StartsWith("/opt/example/nix", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_nix_program_on_the_path_waits_when_an_earlier_phase_used_sudo()
    {
        // Arrange
        using var scenario = new NixScenario(others: Prerequisite) { NixOnPath = "/opt/example/nix" };

        // Act
        var report = await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        commands.FindIndex(static command => command.StartsWith("/opt/example/nix", StringComparison.Ordinal)).ShouldBeGreaterThan(commands.IndexOf("sudo -k"));
        report.Remaining.ShouldHavePending("enable and start nix-daemon.socket", "enable nix-command, flakes in /etc/nix/nix.conf");
    }

    [Fact]
    public async Task A_nix_program_on_the_path_is_set_up_by_a_run_whose_earlier_phases_need_no_sudo()
    {
        // Arrange
        using var scenario = new NixScenario(others: Prerequisite) { NixOnPath = "/opt/example/nix" };
        await scenario.Apply();

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
    }

    [Fact]
    public async Task Without_sudo_no_credentials_keep_a_nix_program_on_the_path_from_being_read()
    {
        // Arrange
        using var scenario = new NixScenario(others: Prerequisite) { NixOnPath = "/opt/example/nix" };
        scenario.Host.Remove("/usr/bin/sudo");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.ShouldHavePending("enable and start nix-daemon.socket", "enable nix-command, flakes in /etc/nix/nix.conf");
    }

    [Theory]
    [InlineData("/nix", "41ed", "1000")]
    [InlineData("/nix/var", "41ed", "1000")]
    [InlineData("/nix/var/nix", "41ed", "1000")]
    [InlineData("/nix/var/nix/profiles", "41ed", "1000")]
    [InlineData("/nix", "41fd", "0")]
    [InlineData("/nix/var/nix/profiles", "43ff", "0")]
    public async Task A_default_program_that_the_account_can_replace_waits_when_an_earlier_phase_used_sudo(string directory, string mode, string owner)
    {
        // Arrange
        using var scenario = new NixScenario(others: Prerequisite);
        scenario.Host.InstallNix();
        scenario.Host.StartDaemon();
        scenario.Host.SetFile(directory, string.Empty, mode, owner);

        // Act
        var report = await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        commands.FindIndex(static command => command.StartsWith(FakeNixHost.DefaultProgram, StringComparison.Ordinal)).ShouldBeGreaterThan(commands.IndexOf("sudo -k"));
        report.Remaining.ShouldHavePending("enable nix-command, flakes in /etc/nix/nix.conf");
    }

    [Fact]
    public async Task A_default_program_that_the_account_can_replace_is_not_started_when_sudo_keeps_its_credentials()
    {
        // Arrange
        using var scenario = NixScenario.Installed("");
        scenario.Host.SetFile("/nix", string.Empty, "41ed", "1000");
        scenario.Host.Failing = "sudo -k";

        // Act
        var report = await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        var first = commands.FindIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal));
        commands[first..].ShouldNotContain(static command => command.StartsWith(FakeNixHost.DefaultProgram, StringComparison.Ordinal));
        report.Remaining.Problems.ShouldContain(static problem => problem.Message.Contains(FakeNixHost.DefaultProgram + " was not started", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_interrupted_installation_whose_program_the_account_can_replace_is_not_finished()
    {
        // Arrange
        using var scenario = NixScenario.InterruptedAfterInstaller();
        scenario.Host.SetFile("/nix", string.Empty, "41ed", "1000");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("must belong to root");
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith(FakeNixHost.DefaultProgram, StringComparison.Ordinal));
        scenario.Host.Find(NixScenario.Saved).ShouldNotBeNull().Content.ShouldBe(NixScenario.Custom);
    }

    [Fact]
    public async Task An_installed_program_that_the_account_can_replace_is_not_started_after_the_installer()
    {
        // Arrange
        using var scenario = new NixScenario();
        scenario.Host.AfterInstall = () => scenario.Host.SetFile("/nix", string.Empty, "41ed", "1000");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldHaveFailedStep("must belong to root");
        var commands = scenario.Host.Commands.ToList();
        commands.FindIndex(static command => command.StartsWith(FakeNixHost.DefaultProgram, StringComparison.Ordinal)).ShouldBeGreaterThan(commands.IndexOf("sudo -k"));
    }

    [Fact]
    public async Task A_nix_program_on_the_path_is_not_started_when_sudo_keeps_its_credentials()
    {
        // Arrange
        using var scenario = new NixScenario { NixOnPath = "/opt/example/nix" };
        scenario.Host.Failing = "sudo -k";

        // Act
        var report = await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        var first = commands.FindIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal));
        commands[first..].ShouldNotContain(static command => command.StartsWith("/opt/example/nix", StringComparison.Ordinal));
        report.Remaining.Problems.ShouldContain(static problem => problem.Message.Contains("/opt/example/nix was not started", StringComparison.Ordinal));
    }
}
