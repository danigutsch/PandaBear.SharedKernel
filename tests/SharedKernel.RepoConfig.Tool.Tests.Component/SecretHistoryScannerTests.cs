namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises the scan of Git history for secrets with a stand-in scanner over real commits.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class SecretHistoryScannerTests
{
    private const int Finding = 19;
    private static readonly string Zero = new('0', 40);

    [Fact]
    public async Task A_clean_range_reports_its_commit_count()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        var run = await history.Scan("rules.toml", "range", history.First, history.Head);

        // Assert
        run.ShouldSucceed("The scanner found nothing in the two commits after the first.");
        run.Output.ShouldBe("Gitleaks scanned requested commit range (2 commits).\n");
    }

    [Fact]
    public async Task The_scanner_reads_an_isolated_copy_with_merge_changes_and_full_redaction()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        await history.Scan("rules.toml", "range", history.First, history.Head);
        var start = history.ScannerStart.ShouldNotBeNull();
        var logOptions = string.Join('\n', start.ArgumentList.Where(static argument => argument.StartsWith("--log-opts=", StringComparison.Ordinal)));

        // Assert
        start.ArgumentList.ShouldContain("--redact=100");
        start.ArgumentList.ShouldContain("--ignore-gitleaks-allow");
        start.ArgumentList.ShouldContain("--config=" + Path.Combine(history.Root, "rules.toml"));
        logOptions.ShouldContain("--diff-merges=separate", StringComparison.Ordinal);
        logOptions.ShouldContain($" {history.First}..{history.Head}", StringComparison.Ordinal);
        start.WorkingDirectory.ShouldNotContain(history.Root, StringComparison.Ordinal);
        start.Environment.Keys.ShouldNotContain("FORGEJO_TOKEN");
        start.Environment["GIT_CONFIG_GLOBAL"].ShouldBe("/dev/null");
    }

    [Fact]
    public async Task A_finding_fails_without_printing_what_the_scanner_wrote()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(Finding);

        // Act
        var run = await history.Scan(null, "full");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe("Gitleaks scanned all fetched history (3 commits).\n");
        run.Error.ShouldBe("Gitleaks detected a finding. Review privately.\n");
    }

    [Fact]
    public async Task A_new_branch_is_scanned_from_its_first_commit()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        var run = await history.Scan(null, "push", Zero, history.Head);

        // Assert
        run.ShouldSucceed("A push with no previous tip scans the ancestry of the new head.");
        run.Output.ShouldBe("Gitleaks scanned new head history (3 commits).\n");
    }

    [Fact]
    public async Task A_push_whose_previous_tip_is_gone_scans_all_fetched_history()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        var run = await history.Scan(null, "push", new string('a', 40), history.Head);

        // Assert
        run.ShouldSucceed("The former tip was rewritten away, so everything fetched is scanned.");
        run.Output.ShouldBe("Gitleaks scanned all fetched history after an unavailable previous push tip (3 commits).\n");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(126)]
    public async Task A_scanner_that_does_not_finish_is_an_incomplete_verification(int scannerExitCode)
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(scannerExitCode);

        // Act
        var run = await history.Scan(null, "full");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBeEmpty();
        run.Error.ShouldBe("Secret history verification failed. Check the checkout, selected commits and trusted scanner.\n");
    }

    [Fact]
    public async Task A_range_whose_head_is_not_checked_out_is_an_incomplete_verification()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        var run = await history.Scan(null, "range", history.Head, history.First);

        // Assert
        run.ExitCode.ShouldBe(2);
        history.ScannerStart.ShouldBeNull();
    }

    [Theory]
    [InlineData]
    [InlineData("everything")]
    [InlineData("range", "abc", "def")]
    [InlineData("full", "extra")]
    public async Task A_selection_that_names_no_history_is_refused_before_the_scanner_starts(params string[] selection)
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        var run = await history.Scan(null, selection);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe("Expected full, range <base> <head>, or push <before> <after> with full commit IDs.\n");
        history.ScannerStart.ShouldBeNull();
    }

    [Fact]
    public async Task A_missing_scanner_is_an_incomplete_verification()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);

        // Act
        var run = await history.ScanWithoutScanner();

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe("Secret history verification failed. Gitleaks is not installed.\n");
    }

    [Fact]
    public async Task The_repo_command_refuses_a_selection_that_names_no_history()
    {
        // Arrange
        using var history = await SecretHistoryScenario.WithScannerExit(0);
        using var commandLine = CommandLineScenario.In(history.Root);

        // Act
        var run = await commandLine.Run("security", "scan-history", "everything", "--root", history.Root);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("Expected full, range <base> <head>, or push <before> <after>", StringComparison.Ordinal);
    }
}
