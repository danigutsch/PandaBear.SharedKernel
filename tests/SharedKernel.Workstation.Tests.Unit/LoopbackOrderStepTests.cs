namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="LoopbackOrderStep"/> adds its prefix policy without losing another row at a restart.</summary>
[Trait(TestTraitNames.CapabilityName, "LoopbackOrder")]
public sealed class LoopbackOrderStepTests
{
    [Fact]
    public async Task A_new_host_gets_the_policy_in_both_tables()
    {
        // Arrange
        PrefixPolicyScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        host.Writes.ShouldBe(
        [
            .. PrefixPolicyScenario.Defaults.Skip(1).Select(static row => $"set {row} persistent"),
            "set 50 0 ::1/128 persistent",
            $"add {PrefixPolicyScenario.Own} active",
            $"set {PrefixPolicyScenario.Own} persistent",
        ]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [Fact]
    public async Task A_plan_names_every_change_and_writes_nothing()
    {
        // Arrange
        PrefixPolicyScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(
        [
            "store the 9 prefix policies in use for the next restart, unchanged",
            "use the prefix policy ::ffff:127.0.0.0/104 60 4",
            "store the prefix policy ::ffff:127.0.0.0/104 60 4 for the next restart",
        ]);
        observation.PlannedChanges.ShouldAllSatisfy(static change => change.Privilege.ShouldBe(ChangePrivilege.Elevated));
        host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_restart_keeps_every_row()
    {
        // Arrange
        PrefixPolicyScenario host = new();
        _ = await StepRun.Apply(host.Step());

        // Act
        host.Restart();

        // Assert
        host.Active.Order(StringComparer.Ordinal).ToArray().ShouldBe(PrefixPolicyScenario.Complete);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(10)]
    public async Task An_interrupted_apply_never_stores_the_policy_without_the_other_rows_and_can_continue(int writes)
    {
        // Arrange
        PrefixPolicyScenario host = new() { AllowedWrites = writes };
        var interrupted = await StepRun.Apply(host.Step());
        var stored = host.Persistent.ToArray();
        host.AllowedWrites = int.MaxValue;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        interrupted.Failure().ShouldNotBeNull().ShouldContain("failed with exit code 1. Zugriff verweigert.", StringComparison.Ordinal);
        stored.ShouldNotContain(PrefixPolicyScenario.Own);
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Persistent.Order(StringComparer.Ordinal).ToArray().ShouldBe(PrefixPolicyScenario.Complete);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    [InlineData(9, false)]
    [InlineData(10, false)]
    public async Task A_restart_after_an_interrupted_apply_never_ends_in_success_with_fewer_rows(int writes, bool isBlocked)
    {
        // Arrange
        PrefixPolicyScenario host = new() { AllowedWrites = writes };
        _ = await StepRun.Apply(host.Step());
        host.AllowedWrites = int.MaxValue;
        host.Restart();
        var plan = await StepRun.Plan(host.Step());

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        plan.Kind.ShouldBe(isBlocked ? ObservationKind.Blocked : ObservationKind.Changes);
        report.IsBlocked.ShouldBe(isBlocked);
        report.IsComplete.ShouldBe(!isBlocked);
        host.Active.Order(StringComparer.Ordinal).SequenceEqual(PrefixPolicyScenario.Complete).ShouldBe(!isBlocked);
    }

    [Fact]
    public async Task A_restart_that_lost_only_a_row_of_an_administrator_blocks()
    {
        // Arrange
        PrefixPolicyScenario host = new() { AllowedWrites = 8 };
        host.Active.Add("45 14 2001:db8::/32");
        _ = await StepRun.Apply(host.Step());
        host.AllowedWrites = int.MaxValue;
        host.Restart();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        host.Active.ShouldNotContain("45 14 2001:db8::/32");
    }

    [Fact]
    public async Task A_restart_with_only_some_stored_defaults_blocks()
    {
        // Arrange
        PrefixPolicyScenario host = new();
        host.Persistent.AddRange(PrefixPolicyScenario.Defaults[..3]);
        host.Restart();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cancellation_after_the_first_stored_row_still_stores_the_others()
    {
        // Arrange
        using CancellationTokenSource source = new();
        PrefixPolicyScenario host = new() { AfterWrite = source.Cancel };
        ConvergenceRun run = new([host.Step()]);

        // Act
        var exception = await Record.ExceptionAsync(async () => await run.Run(apply: true, static (_, _) => true, source.Token));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        host.Persistent.Order(StringComparer.Ordinal).ToArray().ShouldBe([.. PrefixPolicyScenario.Defaults.Order(StringComparer.Ordinal)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(8)]
    public async Task A_failure_while_the_rows_are_stored_warns_about_a_restart(int writes)
    {
        // Arrange
        PrefixPolicyScenario host = new() { AllowedWrites = writes };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldNotBeNull().ShouldEndWith("Zugriff verweigert. Do not restart Windows, and run apply again.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "use the prefix policy ::ffff:127.0.0.0/104 60 4")]
    [InlineData(false, "store the prefix policy ::ffff:127.0.0.0/104 60 4 for the next restart")]
    public async Task A_policy_with_other_values_in_one_table_is_drift(bool isActive, string change)
    {
        // Arrange
        PrefixPolicyScenario host = new();
        _ = await StepRun.Apply(host.Step());
        var table = isActive ? host.Active : host.Persistent;
        table[^1] = "45 4 ::ffff:127.0.0.0/104";
        var plan = await StepRun.Plan(host.Step());

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        plan.Descriptions().ShouldBe([change]);
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Writes[^1].ShouldBe($"set {PrefixPolicyScenario.Own} {(isActive ? "active" : "persistent")}");
    }

    [Fact]
    public async Task A_policy_that_is_stored_alone_gets_the_missing_rows()
    {
        // Arrange
        PrefixPolicyScenario host = new();
        host.Active.Add(PrefixPolicyScenario.Own);
        host.Persistent.Add(PrefixPolicyScenario.Own);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Persistent.Order(StringComparer.Ordinal).ToArray().ShouldBe(PrefixPolicyScenario.Complete);
    }

    [Fact]
    public async Task Rows_that_an_administrator_changed_or_added_stay()
    {
        // Arrange
        PrefixPolicyScenario host = new();
        host.Active[2] = "46 4 ::ffff:0:0/96";
        host.Active.Add("45 14 2001:db8::/32");
        host.Persistent.Add("41 1 ::/0");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Persistent.ShouldContain("46 4 ::ffff:0:0/96");
        host.Persistent.ShouldContain("45 14 2001:db8::/32");
        host.Persistent.ShouldContain("41 1 ::/0");
        host.Active.ShouldContain("40 1 ::/0");
    }

    [Theory]
    [InlineData(0, "::1/128")]
    [InlineData(1, "::/0")]
    [InlineData(2, "::ffff:0:0/96")]
    [InlineData(3, "2002::/16")]
    [InlineData(4, "2001::/32")]
    [InlineData(5, "fc00::/7")]
    [InlineData(6, "3ffe::/16")]
    [InlineData(7, "fec0::/10")]
    [InlineData(8, "::/96")]
    public async Task A_damaged_table_is_never_stored(int index, string prefix)
    {
        // Arrange
        PrefixPolicyScenario host = new();
        host.Active.RemoveAt(index);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe(
            $"The prefix policies of Windows in use have no row for {prefix}, so nothing was stored. Do not restart Windows. The README of this tool has the commands that restore the rows, under \"The order of localhost on Windows\".");
        host.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_higher_precedence_of_the_other_address_blocks(bool isActive)
    {
        // Arrange
        PrefixPolicyScenario host = new();
        if (isActive)
        {
            host.Active[0] = "60 0 ::1/128";
        }
        else
        {
            host.Persistent.Add("60 0 ::1/128");
        }

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("The prefix policy ::1/128 60 0 keeps ::1 first. Give it a precedence below 60.");
        host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_table_that_changes_after_the_plan_is_not_stored()
    {
        // Arrange
        PrefixPolicyScenario host = new();

        // Act
        var report = await StepRun.ApplyAfter(host.Step(), () => host.Active[3] = "31 2 2002::/16");

        // Assert
        report.Failure().ShouldBe("error: The prefix policies changed after they were read, and nothing was changed. Run the command again.");
        host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rows_that_windows_did_not_store_fail_the_apply_before_the_policy_is_used()
    {
        // Arrange
        PrefixPolicyScenario host = new() { LosesPersistentWrites = true };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: Windows did not store the prefix policy ::/0 40 1. Do not restart Windows, and run apply again.");
        host.Active.ShouldNotContain(PrefixPolicyScenario.Own);
    }

    [Theory]
    [InlineData("50 0 ::1/129")]
    [InlineData("50 0")]
    [InlineData("50 0 10.0.0.0/8")]
    [InlineData("50 zero ::1/128")]
    [InlineData("50 0 ::1/128 more")]
    [InlineData("50 0 ::1/128\n50 0 ::1/128")]
    public async Task A_row_that_is_not_understood_blocks(string row)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, row));
        LoopbackOrderStep step = new(new LoopbackOrderDeclaration(true), runner);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason.ShouldNotBeNull().ShouldStartWith("netsh printed a prefix policy", StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task The_table_of_a_real_host_is_understood()
    {
        // Arrange
        PrefixPolicies policies = new(new BoundedProcessRunner(TimeSpan.FromSeconds(30)));

        // Act
        var active = await policies.Read(PrefixPolicies.Active, TestContext.Current.CancellationToken);
        _ = await policies.Read(PrefixPolicies.Persistent, TestContext.Current.CancellationToken);

        // Assert
        active.ShouldNotBeEmpty();
    }
}
