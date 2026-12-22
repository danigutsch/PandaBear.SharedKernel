using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that only periodic snapshot tasks that truly differ are planned for change, so that a converged site plans nothing.</summary>
public sealed class SnapshotPlanTests
{
    private const string Desired = """{"dataset": "pool/data", "name_format": "auto-%Y%m%d", "recursive": false, "lifetime_value": 14, "lifetime_unit": "day", "enabled": true, "minute": "0", "hour": "3", "day": "*", "month": "*", "weekday": "*"}""";

    [Fact]
    public async Task A_converged_site_plans_nothing_and_verifies()
    {
        // Act
        var plan = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(Desired, SnapshotInputs.Live()));

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldSucceed();
        JsonNode.Parse(plan.Output)!["changes_needed"]!.AsArray().ShouldBeEmpty();
        JsonNode.Parse(plan.Output)!["actions"]![0]!["action"]!.GetValue<string>().ShouldBe("noop");
        var verify = await SnapshotInputs.Run("verify", SnapshotInputs.Payload(Desired, SnapshotInputs.Live()));
        verify.ShouldNotLeakSecrets();
        verify.ShouldSucceed();
        verify.Output.ShouldContain("OK snapshot pool/data auto-%Y%m%d: live task already matches", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_task_is_a_create_and_verify_fails_on_it()
    {
        // Arrange
        var payload = SnapshotInputs.Payload(Desired, string.Empty);

        // Act
        var run = await SnapshotInputs.Run("plan", payload);
        var plan = JsonNode.Parse(run.Output)!;

        // Assert
        run.ShouldNotLeakSecrets();
        plan["actions"]![0]!["action"]!.GetValue<string>().ShouldBe("create");
        plan["actions"]![0]!.AsObject().ContainsKey("id").ShouldBeFalse();
        plan["changes_needed"]!.AsArray().Count.ShouldBe(1);
        var verify = await SnapshotInputs.Run("verify", payload);
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(1);
        verify.Error.ShouldContain("FAIL snapshot pool/data auto-%Y%m%d: create needed (no live task matches this dataset and naming schema)", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"lifetime_value": 99}""", "lifetime_value")]
    [InlineData("""{"recursive": true}""", "recursive")]
    [InlineData("""{"enabled": false}""", "enabled")]
    [InlineData("""{"lifetime_unit": "WEEK"}""", "lifetime_unit")]
    [InlineData("""{"schedule": {"minute": "5", "hour": "3", "dom": "*", "month": "*", "dow": "*"}}""", "schedule.minute")]
    [InlineData("""{"schedule": {"minute": "0", "hour": "4", "dom": "*", "month": "*", "dow": "*"}}""", "schedule.hour")]
    [InlineData("""{"schedule": {"minute": "0", "hour": "3", "dom": "15", "month": "*", "dow": "*"}}""", "schedule.dom")]
    [InlineData("""{"schedule": {"minute": "0", "hour": "3", "dom": "*", "month": "2", "dow": "*"}}""", "schedule.month")]
    [InlineData("""{"schedule": {"minute": "0", "hour": "3", "dom": "*", "month": "*", "dow": "1"}}""", "schedule.dow")]
    [InlineData("""{"lifetime_value": 1, "enabled": false}""", "lifetime_value, enabled")]
    public async Task One_changed_field_is_an_update_that_names_only_that_field(string change, string reason)
    {
        // Arrange
        var live = JsonNode.Parse(SnapshotInputs.Live())!.AsObject();
        foreach (var (name, value) in JsonNode.Parse(change)!.AsObject())
        {
            live[name] = value!.DeepClone();
        }

        // Act
        var run = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(Desired, live.ToJsonString()));
        var plan = JsonNode.Parse(run.Output)!;

        // Assert
        run.ShouldNotLeakSecrets();
        plan["actions"]![0]!["action"]!.GetValue<string>().ShouldBe("update");
        plan["actions"]![0]!["reason"]!.GetValue<string>().ShouldBe(reason);
        plan["actions"]![0]!["id"]!.GetValue<int>().ShouldBe(7);
        var verify = await SnapshotInputs.Run("verify", SnapshotInputs.Payload(Desired, live.ToJsonString()));
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(1);
        verify.Error.ShouldContain($"update needed ({reason})", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_unit_is_the_same_singular_or_plural_and_in_any_case_and_a_numeric_schedule_value_equals_its_text()
    {
        // Arrange
        var desired = Desired.Replace("\"day\"", "\"Days\"", StringComparison.Ordinal).Replace("\"minute\": \"0\"", "\"minute\": 0", StringComparison.Ordinal);

        // Act
        var run = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(desired, SnapshotInputs.Live()));
        var plan = JsonNode.Parse(run.Output)!;

        // Assert
        run.ShouldNotLeakSecrets();
        plan["changes_needed"]!.AsArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task Tasks_that_share_a_dataset_are_matched_on_the_naming_schema_as_well()
    {
        // Arrange
        var other = Desired.Replace("auto-%Y%m%d", "hourly-%H", StringComparison.Ordinal);
        var payload = SnapshotInputs.Payload(Desired + "," + other, SnapshotInputs.Live() + "," + SnapshotInputs.Live().Replace("auto-%Y%m%d", "hourly-%H", StringComparison.Ordinal).Replace("\"id\":7", "\"id\":8", StringComparison.Ordinal));

        // Act
        var run = await SnapshotInputs.Run("plan", payload);
        var plan = JsonNode.Parse(run.Output)!;

        // Assert
        run.ShouldNotLeakSecrets();
        plan["actions"]!.AsArray().Select(action => action!["action"]!.GetValue<string>()).ToArray().ShouldBe(["noop", "noop"]);
        var third = SnapshotInputs.Payload(Desired + "," + other, SnapshotInputs.Live());
        var thirdRun = await SnapshotInputs.Run("plan", third);
        thirdRun.ShouldNotLeakSecrets();
        JsonNode.Parse(thirdRun.Output)!["changes_needed"]!.AsArray().ShouldHaveSingleItem()!["action"]!.GetValue<string>().ShouldBe("create");
    }

    [Fact]
    public async Task A_lifetime_may_be_whole_numeric_text_and_a_missing_live_one_is_a_difference()
    {
        // Act
        var desired = Desired.Replace("\"lifetime_value\": 14", "\"lifetime_value\": \" 14 \"", StringComparison.Ordinal);

        // Assert
        var unchangedRun = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(desired, SnapshotInputs.Live()));
        unchangedRun.ShouldNotLeakSecrets();
        JsonNode.Parse(unchangedRun.Output)!["changes_needed"]!.AsArray().ShouldBeEmpty();
        var missing = SnapshotInputs.Live().Replace("\"lifetime_value\":14,", string.Empty, StringComparison.Ordinal);
        var missingRun = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(Desired, missing));
        missingRun.ShouldNotLeakSecrets();
        JsonNode.Parse(missingRun.Output)!["actions"]![0]!["reason"]!.GetValue<string>().ShouldBe("lifetime_value");
    }

    [Theory]
    [InlineData("14.9")]
    [InlineData("true")]
    [InlineData("\"14.9\"")]
    public async Task A_lifetime_that_is_not_a_whole_number_is_refused_and_never_rounded(string value)
    {
        // Arrange
        var desired = Desired.Replace("\"lifetime_value\": 14", $"\"lifetime_value\": {value}", StringComparison.Ordinal);

        // Act
        var result = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(desired, SnapshotInputs.Live()));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("A lifetime value must be a whole number.", StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"desired": []}""", "The snapshot input lacks 'live'.")]
    [InlineData("""{"live": []}""", "The snapshot input lacks 'desired'.")]
    [InlineData("""{"desired": [], "live": [], "extra": 1}""", "The snapshot input has the unknown name 'extra'.")]
    [InlineData("""{"desired": [5], "live": []}""", "A desired task must be a mapping.")]
    [InlineData("""{"desired": [], "live": [5]}""", "A live task must be a mapping.")]
    [InlineData("""{"desired": [{"dataset": "a"}], "live": [{"dataset": "a"}]}""", "A desired task lacks lifetime_value.")]
    [InlineData("""{"desired": [{"dataset": "a", "lifetime_value": 1}], "live": [{"dataset": "a"}]}""", "A desired task lacks lifetime_unit.")]
    [InlineData("""{"desired": [{"dataset": "a", "lifetime_value": [1], "lifetime_unit": "day"}], "live": [{"dataset": "a"}]}""", "A lifetime value must be a whole number.")]
    [InlineData("""{"desired": [{"dataset": "a", "lifetime_value": "many", "lifetime_unit": "day"}], "live": [{"dataset": "a"}]}""", "A lifetime value must be a whole number.")]
    [InlineData("[]", "The snapshot input must be a mapping.")]
    [InlineData("{", "The file is not JSON with unique property names.")]
    public async Task An_input_that_cannot_be_compared_is_refused_and_plan_prints_nothing(string payload, string message)
    {
        // Act
        var result = await SnapshotInputs.Run("plan", payload);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Invalid snapshot input: " + message, StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_version_is_accepted_and_an_input_that_is_missing_is_refused_without_a_path()
    {
        // Act, Assert
        var emptyRun = await SnapshotInputs.Run("plan", """{"version": 1, "desired": [], "live": []}""");
        emptyRun.ShouldNotLeakSecrets();
        emptyRun.ExitCode.ShouldBe(0);
        var missing = await Invoke("storage", "snapshots", "plan", "--input", "private-absent.json");
        missing.ExitCode.ShouldBe(2);
        missing.Error.ShouldContain("Invalid snapshot input: The file cannot be read.", StringComparison.Ordinal);
        missing.Error.ShouldNotContain("private-absent", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_and_null_fields_are_read_as_the_middleware_reads_them()
    {
        // Act
        var notEnabled = Desired.Replace("\"enabled\": true", "\"enabled\": null", StringComparison.Ordinal);

        // Assert
        var disabledRun = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(notEnabled, SnapshotInputs.Live()));
        disabledRun.ShouldNotLeakSecrets();
        JsonNode.Parse(disabledRun.Output)!["actions"]![0]!["reason"]!.GetValue<string>().ShouldBe("enabled");
        var unscheduled = Desired.Replace("\"enabled\": true, ", string.Empty, StringComparison.Ordinal);
        var live = JsonNode.Parse(SnapshotInputs.Live())!.AsObject();
        live["schedule"] = "none";
        live.Remove("id");
        var run = await SnapshotInputs.Run("plan", SnapshotInputs.Payload(unscheduled, live.ToJsonString()));
        run.ShouldNotLeakSecrets();
        var plan = JsonNode.Parse(run.Output)!;
        plan["actions"]![0]!["reason"]!.GetValue<string>().ShouldBe("schedule.minute, schedule.hour, schedule.dom, schedule.month, schedule.dow");
        plan["actions"]![0]!.AsObject().ContainsKey("id").ShouldBeTrue();
        SnapshotPlanner.NormalizeUnit(null).ShouldBe(string.Empty);
        SnapshotPlanner.NormalizeUnit(JsonValue.Create(0)).ShouldBe(string.Empty);
        SnapshotPlanner.NormalizeUnit(JsonValue.Create(" Weeks ")).ShouldBe("WEEK");
    }
}
