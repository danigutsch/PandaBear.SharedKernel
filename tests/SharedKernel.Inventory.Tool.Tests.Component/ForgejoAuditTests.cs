namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the audit finds merges that landed before their required checks were green, and excuses only declared ones.</summary>
public sealed class ForgejoAuditTests
{
    private const string Context = FakeForgejo.Reported;

    [Fact]
    public async Task A_merge_while_the_required_check_was_still_pending_is_reported_and_fails_the_audit()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 12, "2026-03-01T10:00:00Z", "a1", FakeForgejo.Status(Context, "pending", "2026-03-01T09:50:00Z"), FakeForgejo.Status(Context, "success", "2026-03-01T10:20:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("OVERRIDE acme/widgets#12: merged 2026-03-01T10:00:00Z before required checks were green ('ci / build (pull_request)' green 2026-03-01T10:20:00Z) and is not declared under knownOverrides", StringComparison.Ordinal);
        result.Output.ShouldContain("Audit failed: 1 pull request(s)", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_check_that_never_went_green_is_reported_as_never()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 13, "2026-03-01T10:00:00Z", "a2", FakeForgejo.Status(Context, "failure", "2026-03-01T09:55:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("green never", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_known_override_with_a_reason_is_reported_and_passes()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 12, "2026-03-01T10:00:00Z", "a1", FakeForgejo.Status(Context, "success", "2026-03-01T10:20:00Z"));

        // Act
        var result = await f.Run("protection", "audit", ForgejoDeclarations.WithKnownOverrides(ForgejoDeclarations.Override(12)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("ACKNOWLEDGED acme/widgets#12: merged 2026-03-01T10:00:00Z before required checks were green", StringComparison.Ordinal);
        result.Output.ShouldContain(": runner was down; every check passed afterwards", StringComparison.Ordinal);
        result.Output.ShouldContain("Audit passed.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_known_override_excuses_only_its_own_repository_and_number()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 12, "2026-03-01T10:00:00Z", "a1", FakeForgejo.Status(Context, "success", "2026-03-01T10:20:00Z"));

        // Act, Assert
        var excused = await f.Run("protection", "audit", ForgejoDeclarations.WithKnownOverrides(ForgejoDeclarations.Override(12)));
        excused.ShouldNotLeakSecrets();
        excused.ExitCode.ShouldBe(0);
        var otherNumber = await f.Run("protection", "audit", ForgejoDeclarations.WithKnownOverrides(ForgejoDeclarations.Override(11)));
        otherNumber.ShouldNotLeakSecrets();
        otherNumber.ExitCode.ShouldBe(1);
        var otherRepository = await f.Run("protection", "audit", ForgejoDeclarations.WithKnownOverrides(ForgejoDeclarations.Override(12).Replace("acme/widgets", "acme/scratch", StringComparison.Ordinal)));
        otherRepository.ShouldNotLeakSecrets();
        otherRepository.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_merge_after_a_green_status_is_not_reported_even_when_a_later_status_repeats_it()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 20, "2026-03-01T10:00:00Z", "b1", FakeForgejo.Status(Context, "success", "2026-03-01T09:40:00Z"), FakeForgejo.Status(Context, "success", "2026-03-01T10:30:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("OVERRIDE", StringComparison.Ordinal);
        result.Output.ShouldContain("OK acme/widgets: 1 merge(s) audited since the beginning", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_status_that_turned_green_at_the_moment_of_the_merge_is_not_late()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 21, "2026-03-01T10:00:00Z", "b2", FakeForgejo.Status(Context, "success", "2026-03-01T10:00:00+00:00"));

        // Act, Assert
        var audited = await f.Run("protection", "audit");
        audited.ShouldNotLeakSecrets();
        audited.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Times_are_compared_as_instants_not_as_text()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 22, "2026-03-01T12:00:00+02:00", "b3", FakeForgejo.Status(Context, "success", "2026-03-01T09:30:00Z"));

        // Act, Assert
        var audited = await f.Run("protection", "audit");
        audited.ShouldNotLeakSecrets();
        audited.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Merges_before_the_rule_existed_are_not_audited()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main", createdAt: "2026-02-01T00:00:00Z");
        f.Forge.AddMerge("acme/widgets", 5, "2026-01-15T10:00:00Z", "c1", FakeForgejo.Status(Context, "success", "2026-01-15T11:00:00Z"));
        f.Forge.AddMerge("acme/widgets", 6, "2026-02-15T10:00:00Z", "c2", FakeForgejo.Status(Context, "success", "2026-02-15T09:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("acme/widgets#5", StringComparison.Ordinal);
        result.Output.ShouldContain("1 merge(s) audited since 2026-02-01T00:00:00Z", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_context_that_did_not_exist_yet_does_not_count_against_an_older_merge()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 30, "2026-01-01T10:00:00Z", "d1");
        f.Forge.AddMerge("acme/widgets", 31, "2026-02-01T10:00:00Z", "d2", FakeForgejo.Status(Context, "success", "2026-02-01T09:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"required context '{Context}' first reported 2026-02-01T09:00:00Z", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_required_check_that_never_arrived_after_the_repository_reported_it_is_an_override()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 40, "2026-01-01T10:00:00Z", "e1", FakeForgejo.Status(Context, "success", "2025-12-31T09:00:00Z"));
        f.Forge.AddMerge("acme/widgets", 41, "2026-02-01T10:00:00Z", "e2");

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("OVERRIDE acme/widgets#41", StringComparison.Ordinal);
        result.Output.ShouldContain("green never", StringComparison.Ordinal);
        result.Output.ShouldNotContain("acme/widgets#40", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_merge_at_the_very_moment_the_repository_first_reported_the_check_is_an_override_when_it_carried_no_status()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 60, "2026-02-01T10:00:00Z", "a601");
        f.Forge.AddMerge("acme/widgets", 61, "2026-02-02T10:00:00Z", "a611", FakeForgejo.Status(Context, "success", "2026-02-01T10:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("OVERRIDE acme/widgets#60", StringComparison.Ordinal);
        result.Output.ShouldNotContain("acme/widgets#61", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_merge_one_second_before_the_first_report_of_the_check_is_not_an_override()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 62, "2026-02-01T09:59:59Z", "a621");
        f.Forge.AddMerge("acme/widgets", 63, "2026-02-02T10:00:00Z", "a631", FakeForgejo.Status(Context, "success", "2026-02-01T10:00:00Z"));

        // Act, Assert
        var audited = await f.Run("protection", "audit");
        audited.ShouldNotLeakSecrets();
        audited.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_merge_at_the_very_moment_the_rule_was_created_is_audited()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main", createdAt: "2026-02-01T00:00:00Z");
        f.Forge.AddMerge("acme/widgets", 64, "2026-02-01T00:00:00Z", "a641", FakeForgejo.Status(Context, "success", "2026-02-01T00:00:01Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("OVERRIDE acme/widgets#64", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lone_late_status_on_the_head_is_an_override_not_its_own_excuse()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 50, "2026-02-01T10:00:00Z", "f1", FakeForgejo.Status(Context, "success", "2026-02-01T11:00:00Z"));

        // Act, Assert
        var audited = await f.Run("protection", "audit");
        audited.ShouldNotLeakSecrets();
        audited.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Pull_requests_closed_without_a_merge_are_ignored()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 60, null, "a601", FakeForgejo.Status(Context, "failure", "2026-02-01T11:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("0 merge(s) audited", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_thirty_most_recently_updated_merges_are_audited()
    {
        // Arrange
        using var f = new ForgejoFixture();
        for (var number = 1; number <= 30; number++)
        {
            f.Forge.AddMerge("acme/widgets", number, "2026-03-01T10:00:00Z", $"{number:x4}", FakeForgejo.Status(Context, "success", "2026-03-01T09:00:00Z"));
        }

        f.Forge.AddMerge("acme/widgets", 31, "2026-03-01T10:00:00Z", "00ff", FakeForgejo.Status(Context, "success", "2026-03-01T11:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("30 merge(s) audited", StringComparison.Ordinal);
        f.Forge.Requests.ShouldContain(static r => r.Path.Contains("state=closed&sort=recentupdate&limit=30", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Statuses_beyond_the_first_page_are_read()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var noise = Enumerable.Range(0, 60).Select(static n => FakeForgejo.Status($"other-{n}", "success", "2026-03-01T09:00:00Z"));
        f.Forge.AddMerge("acme/widgets", 70, "2026-03-01T10:00:00Z", "ab", [.. noise, FakeForgejo.Status(Context, "success", "2026-03-01T09:00:00Z")]);

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_repository_that_requires_only_approvals_has_no_check_to_audit()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var declaration = ForgejoFixture.Declaration.Replace("      statusChecks:\n        - \"ci / build (pull_request)\"\n", string.Empty, StringComparison.Ordinal);

        // Act
        var result = await f.Run("protection", "audit", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Forge.Requests.ShouldNotContain(static r => r.Path.Contains("/pulls", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_malformed_timestamp_is_an_unconfirmed_audit_not_a_pass()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 80, "yesterday", "ac", FakeForgejo.Status(Context, "success", "2026-03-01T09:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveConfirmed();
    }

    [Fact]
    public async Task A_required_status_without_a_creation_time_is_an_unconfirmed_audit()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 81, "2026-03-01T10:00:00Z", "ad", new System.Text.Json.Nodes.JsonObject { ["context"] = Context, ["status"] = "success" });

        // Act, Assert
        var audited = await f.Run("protection", "audit");
        audited.ShouldNotLeakSecrets();
        audited.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_wrong_token_or_a_missing_section_is_a_failure_that_reads_nothing()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var wrong = await f.Run("protection", "audit", delegateToken: "wrong-token");

        // Assert
        wrong.ShouldNotLeakSecrets();
        wrong.ExitCode.ShouldBe(2);
        wrong.Output.ShouldContain("HTTP 401", StringComparison.Ordinal);
        var onlyAccess = ForgejoFixture.Declaration[..ForgejoFixture.Declaration.IndexOf("protection:", StringComparison.Ordinal)] + ForgejoFixture.Declaration[ForgejoFixture.Declaration.IndexOf("access:", StringComparison.Ordinal)..];
        var audited = await f.Run("protection", "audit", onlyAccess);
        audited.ShouldNotLeakSecrets();
        audited.Output.ShouldContain("no protection section", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("    - repo: acme/widgets\n")]
    [InlineData("    - pull: 3\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 0\n")]
    [InlineData("    - repo: acme/widgets\n      pull: three\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 3\n      note: x\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 3\n      mergedAt: yesterday\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 3\n    - repo: acme/widgets\n      pull: 3\n")]
    [InlineData("    - repo: widgets\n      pull: 3\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 3\n      reason: ~\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 3\n")]
    [InlineData("    - repo: acme/widgets\n      pull: 3\n      reason: ''\n")]
    public async Task An_invalid_known_override_never_reads_the_credential_or_starts_the_transport(string entries)
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        foreach (var verb in new[] { "audit", "plan" })
        {
            var run = await f.Run("protection", verb, ForgejoDeclarations.WithKnownOverrides(entries));
            run.ShouldNotLeakSecrets();
            run.ExitCode.ShouldBe(2);
        }

        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_with_known_overrides_and_a_timestamp_still_drives_the_existing_commands()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var declaration = ForgejoDeclarations.WithKnownOverrides(ForgejoDeclarations.Override(3) + "      mergedAt: 2026-03-01T10:00:00Z\n");
        var planned = await f.Run("protection", "plan", declaration);

        // Assert
        planned.ShouldNotLeakSecrets();
        planned.ExitCode.ShouldBe(0);
        var audited = await f.Run("protection", "audit", declaration);
        audited.ShouldNotLeakSecrets();
        audited.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_closed_pull_request_without_a_usable_head_commit_is_skipped_not_guessed_at()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("acme/widgets/pulls", """[{"number":1,"merged_at":"2026-03-01T10:00:00Z"},{"number":2,"merged_at":"2026-03-01T10:00:00Z","head":{"sha":"not-hex"}},{"number":3,"merged_at":null,"head":{"sha":"ab"}}]""");

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("0 merge(s) audited", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_override_whose_pull_request_has_no_usable_number_is_an_unconfirmed_audit()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddMerge("acme/widgets", 0, "2026-03-01T10:00:00Z", "ae", FakeForgejo.Status(Context, "success", "2026-03-01T11:00:00Z"));

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveConfirmed();
    }

    [Fact]
    public async Task Several_required_contexts_are_judged_independently()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRepository("acme/widgets", ["a", "b"]);
        var declaration = ForgejoFixture.Declaration.Replace("        - \"ci / build (pull_request)\"\n", "        - \"a\"\n        - \"b\"\n", StringComparison.Ordinal);
        f.Forge.AddMerge("acme/widgets", 90, "2026-03-01T10:00:00Z", "af", FakeForgejo.Status("a", "success", "2026-03-01T09:00:00Z"), FakeForgejo.Status("b", "pending", "2026-03-01T09:00:00Z"), FakeForgejo.Status("b", "success", "2026-03-01T10:05:00Z"));

        // Act
        var result = await f.Run("protection", "audit", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("('b' green 2026-03-01T10:05:00Z)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("'a' green", StringComparison.Ordinal);
    }
}
