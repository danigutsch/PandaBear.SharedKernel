using System.Text.Json;
using static SharedKernel.Inventory.Tool.Tests.Component.PlacementSite;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the full run: every declared service is held to its own facts, so a new service cannot be placed silently and a placement cannot drift from its reason.</summary>
public sealed class PlacementCheckTests
{
    [Fact]
    public async Task A_declaration_that_agrees_with_its_facts_passes_in_an_ordered_report()
    {
        // Act
        var run = await Run(Document(Row("zeta", "{pin: pool_data}") + Row("alpha-app", "{}"), $"[{Declares("zeta", "alpha")}, {Declares("alpha-app", "beta")}]"), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("ok   alpha-app: declared=beta advised=beta gate=default\nok   zeta: declared=alpha advised=alpha gate=pin:pool_data\n");
        run.Error.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_same_tree_passes_in_one_mode_and_fails_in_the_other_so_the_mode_reaches_the_gates()
    {
        // Act
        var document = Document(Row("transcoder", "{pin: igpu_transcode}"), $"[{Declares("transcoder", "alpha")}]");
        var checkRun = await Run(document, "check");

        // Assert
        checkRun.ShouldNotLeakSecrets();
        checkRun.ExitCode.ShouldBe(0);
        var constrained = await Run(document, "check", "--mode", "constrained");
        constrained.ShouldNotLeakSecrets();

        constrained.ExitCode.ShouldBe(1);
        constrained.Output.ShouldBe("FAIL transcoder: declared=alpha advised=beta gate=ram:transcode\n  error=transcoder is declared on alpha but its facts put it on beta (gate ram:transcode)\n");
    }

    [Fact]
    public async Task A_declared_service_without_facts_fails()
    {
        // Act
        var run = await Run(Document(Row("other", "{}"), $"[{Declares("orphan", "beta")}, {Declares("other", "beta")}]"), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("FAIL orphan: declared=beta advised=- gate=-\n  error=orphan declares a host but no placement facts\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dropping_the_one_fact_that_justifies_a_placement_fails_it()
    {
        // Act
        var run = await Check("{}", "alpha");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("svc is declared on alpha but its facts put it on beta (gate default)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_movable_service_is_a_move_candidate_and_not_a_failure()
    {
        // Act
        var run = await Check("{}", "alpha", extra: ", movable: true");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("MOVE svc: declared=alpha advised=beta gate=default\n");
    }

    [Fact]
    public async Task A_household_declaration_that_is_not_movable_fails_on_a_rollback_instead_of_being_listed_as_a_move()
    {
        // Arrange
        var facts = "{household_facing: true}";

        // Act, Assert
        var checkRun = await Check(facts, "alpha");
        checkRun.ShouldNotLeakSecrets();
        checkRun.ExitCode.ShouldBe(0);
        var rolledBack = await Check(facts, "alpha", "constrained");
        rolledBack.ShouldNotLeakSecrets();
        var advisory = await Check(facts, "alpha", "constrained", ", movable: true");
        advisory.ShouldNotLeakSecrets();

        rolledBack.ExitCode.ShouldBe(1);
        rolledBack.Output.ShouldContain("advised=beta", StringComparison.Ordinal);
        advisory.Output.ShouldStartWith("MOVE svc", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_service_declared_by_two_sources_that_disagree_fails_naming_both()
    {
        // Act
        var run = await Run(Document(Row("svc", "{}"), $"[{{service: svc, host: beta, source: apps}}, {{service: svc, host: alpha, source: catalog}}]"), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("error=svc: catalog says alpha, apps says beta\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_service_declared_twice_on_the_same_host_is_one_declaration()
    {
        // Act
        var run = await Run(Document(Row("svc", "{}"), $"[{Declares("svc", "beta")}, {Declares("svc", "beta")}]"), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldBe("ok   svc: declared=beta advised=beta gate=default\n");
    }

    [Theory]
    [InlineData("constrained")]
    [InlineData("unconstrained")]
    public async Task A_pending_move_is_reported_and_not_failed(string mode)
    {
        // Act
        var run = await Check("{essential: true, pending_move: alpha}", "beta", mode);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("MOVE svc: declared=beta advised=alpha gate=recoverability pending_move=alpha\n");
    }

    [Theory]
    [InlineData("constrained")]
    [InlineData("unconstrained")]
    public async Task A_pending_move_marker_cannot_outlive_its_move(string mode)
    {
        // Act
        var run = await Check("{essential: true, pending_move: alpha}", "alpha", mode);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("the move is done, drop the marker", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mode_rollback_holds_a_pending_move_instead_of_erasing_it()
    {
        // Arrange
        var facts = "{household_facing: true, pending_move: alpha}";

        var held = await Check(facts, "beta", "constrained");
        held.ShouldNotLeakSecrets();

        // Act
        var moving = await Check(facts, "beta", "unconstrained");

        // Assert
        moving.ShouldNotLeakSecrets();
        held.ShouldSucceed();
        held.Output.ShouldStartWith("HOLD svc: declared=beta advised=beta gate=ram:household pending_move=alpha", StringComparison.Ordinal);
        moving.Output.ShouldStartWith("MOVE svc: declared=beta advised=alpha", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{cpu_heavy: true, pending_move: alpha}", "beta", "unconstrained")]
    [InlineData("{pending_move: alpha}", "beta", "constrained")]
    [InlineData("{essential: true, pending_move: beta}", "alpha", "unconstrained")]
    [InlineData("{essential: true, pending_move: gamma}", "beta", "unconstrained")]
    [InlineData("{essential: true, pending_move: gamma}", "beta", "constrained")]
    [InlineData("{household_facing: true, pending_move: beta}", "alpha", "unconstrained")]
    public async Task A_marker_that_nothing_would_act_on_fails(string facts, string declared, string mode)
    {
        // Act
        var run = await Check(facts, declared, mode);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("nothing would act on the marker", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_planned_row_is_held_only_during_a_rollback_and_only_when_the_decision_is_its_host()
    {
        // Arrange
        var planned = ", planned: true";

        var held = await Check("{household_facing: true}", "alpha", "constrained", planned);
        held.ShouldNotLeakSecrets();
        var wrong = await Check("{cpu_heavy: true}", "alpha", "constrained", planned);
        wrong.ShouldNotLeakSecrets();
        var live = await Check("{household_facing: true}", "alpha", "constrained");
        live.ShouldNotLeakSecrets();

        // Act
        var forgotten = await Check("{household_facing: true}", "beta", "unconstrained", planned);

        // Assert
        forgotten.ShouldNotLeakSecrets();
        held.Output.ShouldStartWith("HOLD svc", StringComparison.Ordinal);
        wrong.ExitCode.ShouldBe(1);
        live.ExitCode.ShouldBe(1);
        forgotten.ExitCode.ShouldBe(1);
        forgotten.Output.ShouldNotContain("HOLD", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("constrained")]
    [InlineData("unconstrained")]
    public async Task A_planned_row_carries_no_pending_move(string mode)
    {
        // Act
        var run = await Check("{household_facing: true, pending_move: alpha}", "beta", mode, ", planned: true");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("planned and runs nowhere", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_is_held_while_memory_does_not_decide()
    {
        // Act
        var run = await Check("{household_facing: true, pending_move: beta}", "alpha");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldNotContain("HOLD", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_that_nothing_declares_are_still_validated_and_a_clean_proposal_is_silent()
    {
        // Arrange
        var facts = Row("contradiction", "{proposal: true, cpu_heavy: true, household_facing: true}") + Row("stale", "{essential: true}")
            + Row("proposal-with-marker", "{proposal: true, pending_move: alpha}") + Row("clean-proposal", "{proposal: true, cpu_heavy: true}") + Row("bad", "{pin: a_second_nic}");

        // Act
        var run = await Run(Document(facts), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        var lines = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(static l => !l.StartsWith("  ", StringComparison.Ordinal)).Select(static l => l.Split(':')[0]).ToArray();
        lines.ShouldBe(["FAIL bad", "FAIL contradiction", "FAIL proposal-with-marker", "FAIL stale"]);
        run.Output.ShouldContain("a stale row", StringComparison.Ordinal);
        run.Output.ShouldContain("nothing for pending_move to move", StringComparison.Ordinal);
        run.Output.ShouldContain("split into two rows", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_malformed_row_fails_that_row_and_never_the_run()
    {
        // Arrange
        var facts = Row("svc", "{pending_move: [alpha]}") + Row("fine", "{essential: true}");

        // Act
        var run = await Run(Document(facts, $"[{Declares("svc", "alpha")}, {Declares("fine", "alpha")}]"), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("ok   fine: declared=alpha advised=alpha gate=recoverability", StringComparison.Ordinal);
        run.Output.ShouldContain("FAIL svc: declared=alpha advised=- gate=-", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_with_no_value_states_nothing_and_a_name_that_yaml_reads_as_something_else_must_be_quoted()
    {
        // Act
        var run = await Run(Document("  empty:\n  on: {}\n  404: {}\n  \"on-quoted\": {}\n  '404x': {}\n  1password: {}\n", $"[{Declares("empty", "beta")}]"), "check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("ok   empty: declared=beta advised=beta gate=default", StringComparison.Ordinal);
        run.Output.ShouldContain("on: facts key 'on' is not a service name - YAML reads it as a boolean or null; quote it", StringComparison.Ordinal);
        run.Output.ShouldContain("facts key '404' is not a service name - YAML reads it as a number", StringComparison.Ordinal);
        run.Output.ShouldNotContain("on-quoted: facts key", StringComparison.Ordinal);
        run.Output.ShouldNotContain("1password: facts key", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_JSON_report_keeps_its_keys_in_ordinal_order_and_only_the_ones_that_apply()
    {
        // Arrange
        var facts = Row("held", "{household_facing: true, pending_move: alpha}") + Row("plain", "{essential: true}") + Row("bad", "{x: 1}");
        var declared = $"[{Declares("held", "beta")}, {Declares("plain", "alpha")}]";

        // Act
        var run = await Run(Document(facts, declared, "mode: constrained"), "check", "--json");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        using var document = JsonDocument.Parse(run.Output);
        var rows = document.RootElement.EnumerateArray().ToArray();
        rows.Select(static r => r.GetProperty("service").GetString()).ToArray().ShouldBe(["held", "plain", "bad"]);
        rows[0].EnumerateObject().Select(static p => p.Name).ToArray().ShouldBe(["advised", "declared", "gate", "held", "move_candidate", "ok", "pending_move", "service"]);
        rows[1].EnumerateObject().Select(static p => p.Name).ToArray().ShouldBe(["advised", "declared", "gate", "move_candidate", "ok", "service"]);
        rows[2].EnumerateObject().Select(static p => p.Name).ToArray().ShouldBe(["advised", "declared", "error", "gate", "move_candidate", "ok", "service"]);
        rows[2].GetProperty("declared").ValueKind.ShouldBe(JsonValueKind.Null);
        run.Output.ShouldStartWith("[\n  {\n    \"advised\"", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_declaration_reports_nothing_and_passes()
    {
        // Act
        var run = await Run("version: 1\nmode: constrained\n" + Hosts + "\nfacts: {}\n", "check", "--json");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("[]\n");
    }
}
