namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the gates in the order that decides them: a pin, a replication direction and recoverability are settled before memory is consulted, and memory decides only what nothing else decided.</summary>
public sealed class PlacementGateTests
{
    [Theory]
    [InlineData("{pin: storage_address}", "constrained", "alpha", "pin:storage_address")]
    [InlineData("{pin: storage_local}", "unconstrained", "alpha", "pin:storage_local")]
    [InlineData("{pin: pool_data}", "constrained", "alpha", "pin:pool_data")]
    [InlineData("{pin: usb_radio, addon: community}", "constrained", "gamma", "pin:usb_radio")]
    [InlineData("{replication_primary: true}", "constrained", "alpha", "replication-direction")]
    [InlineData("{replication_primary: true}", "unconstrained", "alpha", "replication-direction")]
    [InlineData("{essential: true}", "constrained", "alpha", "recoverability")]
    [InlineData("{pin: igpu_transcode}", "constrained", "beta", "ram:transcode")]
    [InlineData("{pin: igpu_transcode}", "unconstrained", "alpha", "ram:transcode")]
    [InlineData("{cpu_heavy: true}", "constrained", "beta", "cpu")]
    [InlineData("{cpu_heavy: true}", "unconstrained", "beta", "cpu")]
    [InlineData("{addon: community, automation_adjacent: true}", "constrained", "gamma", "appliance")]
    [InlineData("{addon: community, role: secondary}", "unconstrained", "gamma", "appliance")]
    [InlineData("{addon: community, role: primary}", "constrained", "beta", "default")]
    [InlineData("{addon: appliance}", "unconstrained", "beta", "default")]
    [InlineData("{household_facing: true}", "constrained", "beta", "ram:household")]
    [InlineData("{household_facing: true}", "unconstrained", "alpha", "ram:household")]
    [InlineData("{}", "constrained", "beta", "default")]
    [InlineData("{why: nothing pins it}", "unconstrained", "beta", "default")]
    public async Task The_first_gate_that_answers_decides(string facts, string mode, string host, string gate)
    {
        // Act
        var run = await PlacementSite.Advise(facts, mode);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe($"svc: {host} ({mode}, gate {gate})\n");
    }

    [Theory]
    [InlineData("{essential: true, addon: community, automation_adjacent: true}", "alpha", "recoverability")]
    [InlineData("{essential: true, household_facing: true}", "alpha", "recoverability")]
    [InlineData("{replication_primary: true, essential: true}", "alpha", "replication-direction")]
    public async Task Recoverability_outranks_deployability_and_the_household_in_the_mode_where_they_disagree(string facts, string host, string gate)
    {
        // Act
        var run = await PlacementSite.Advise(facts, "constrained");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldBe($"svc: {host} (constrained, gate {gate})\n");
    }

    [Fact]
    public async Task A_primary_that_merely_has_an_addon_may_be_cpu_heavy()
    {
        // Act
        var run = await PlacementSite.Advise("{cpu_heavy: true, addon: community}");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldBe("svc: beta (unconstrained, gate cpu)\n");
    }

    [Theory]
    [InlineData("{essential: true}")]
    [InlineData("{pin: pool_data}")]
    [InlineData("{pin: igpu_transcode}")]
    [InlineData("{addon: community}")]
    public async Task Household_facing_beside_a_fact_naming_the_same_host_is_allowed(string same)
    {
        // Act
        var run = await PlacementSite.Advise("{household_facing: true, " + same[1..]);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
    }

    [Theory]
    [InlineData("{pin: usb_radio}", "no add-on exists")]
    [InlineData("{pin: pool_data, addon: official}", "contradict each other")]
    [InlineData("{needs_gpu: true}", "fact(s) ['needs_gpu']")]
    [InlineData("{why: x, a: 1, b: 2}", "['a', 'b']")]
    [InlineData("{pin: a_second_nic}", "pin a_second_nic is not one of ['igpu_transcode', 'pool_data', 'storage_address', 'storage_local', 'usb_radio']")]
    [InlineData("{pin: [pool_data]}", "pin a list is not one of")]
    [InlineData("{addon: {kind: official}}", "addon a mapping is not one of")]
    [InlineData("{role: [secondary]}", "role a list is not one of")]
    [InlineData("{role: null}", "role null is not one of")]
    [InlineData("{household_facing: 'no'}", "household_facing must be true or false, not 'no'")]
    [InlineData("{essential: yes}", "essential must be true or false, not yes")]
    [InlineData("{cpu_heavy: true, household_facing: true}", "split into two rows")]
    [InlineData("{pending_move: true}", "pending_move names the destination host, one of ['alpha', 'beta', 'gamma'], not true")]
    [InlineData("{pending_move: elsewhere}", "not elsewhere")]
    [InlineData("{pending_move: [alpha]}", "not a list")]
    [InlineData("{pin: &x pool_data, addon: *x}", "addon an alias is not one of")]
    [InlineData("{pin: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa}", "pin aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa is not one of")]
    [InlineData("&r {pin: pool_data}", "not a mapping")]
    [InlineData("{pin: pool_data, pin: usb_radio}", "fact 'pin' is stated twice")]
    [InlineData("[pin, pool_data]", "facts must be a mapping of fact: value, not a list")]
    [InlineData("alpha", "not alpha")]
    [InlineData("{[a]: b}", "a fact is named by a word, not a list")]
    public async Task Facts_that_cannot_be_placed_are_refused_and_never_guessed(string facts, string reason)
    {
        // Act
        var run = await PlacementSite.Advise(facts);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldBeRefusedWithoutStandardOutput();
        run.Error.ShouldContain(reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("essential: true")]
    [InlineData("replication_primary: true")]
    [InlineData("pin: igpu_transcode")]
    [InlineData("pin: pool_data")]
    [InlineData("addon: official, automation_adjacent: true")]
    [InlineData("addon: community, role: secondary")]
    [InlineData("addon: appliance")]
    public async Task Cpu_heavy_is_never_silently_outranked(string clash)
    {
        // Act, Assert
        foreach (var mode in PlacementModes.Names)
        {
            var run = await PlacementSite.Advise("{cpu_heavy: true, " + clash + "}", mode);
            run.ShouldNotLeakSecrets();

            run.ShouldFail(2, "cpu_heavy cannot be combined with");
            run.Error.ShouldContain("split the CPU half into its own row", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("pin: usb_radio, addon: community", "pin usb_radio")]
    [InlineData("addon: official, automation_adjacent: true", "addon on the appliance")]
    [InlineData("addon: community, role: secondary", "addon on the appliance")]
    [InlineData("addon: appliance", "addon on the appliance")]
    public async Task Household_facing_is_never_silently_outranked(string clash, string named)
    {
        // Act
        var run = await PlacementSite.Advise("{household_facing: true, " + clash + "}");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(2, "household_facing cannot be combined with");
        run.Error.ShouldContain(named, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cpu_clash_names_every_fact_that_collides()
    {
        // Act
        var run = await PlacementSite.Advise("{cpu_heavy: true, essential: true, pin: pool_data}");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Error.ShouldContain("['essential', 'pin']", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Asking_for_a_service_without_facts_points_at_the_declaration_and_answers_nothing()
    {
        // Act
        var run = await PlacementSite.Run(PlacementSite.Document(PlacementSite.Row("known", "{}")), "advise", "--service", "no-such-service\u001b[2J");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldBeRefusedWithoutStandardOutput();
        run.Error.ShouldContain("no-such-service?[2J: no placement facts", StringComparison.Ordinal);
        run.Error.ShouldContain("facts section of the declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_JSON_answer_says_which_mode_produced_it()
    {
        // Act
        var run = await PlacementSite.Run(PlacementSite.Document(PlacementSite.Row("svc", "{pin: igpu_transcode}"), mode: "mode: constrained"), "advise", "--service", "svc", "--json");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("{\"service\":\"svc\",\"host\":\"beta\",\"gate\":\"ram:transcode\",\"mode\":\"constrained\"}\n");
    }
}
