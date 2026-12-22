using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the comparison of desired and live app configuration, and that no value ever reaches the transcript.</summary>
public sealed class AppConfigTests
{
    private const string Desired = """{"network": {"web_port": {"host_ips": ["0.0.0.0"]}, "ssh_port": {"host_ips": ["0.0.0.0"]}}, "secret_value": "fixture-one"}""";
    private const string Current = """{"network": {"web_port": {"host_ips": ["0.0.0.0"], "port_number": 3000}, "ssh_port": {"host_ips": ["0.0.0.0"], "port_number": 2222}}, "ix": {"provider": "x"}, "secret_value": "fixture-two"}""";
    private const string Paths = """[["network", "web_port", "host_ips"], ["network", "ssh_port", "host_ips"]]""";

    [Fact]
    public async Task A_subset_that_matches_is_equal_whatever_else_the_live_document_holds()
    {
        // Act
        var plan = await AppConfigRunner.Run("plan", Desired, Current, Paths);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldSucceed();
        var result = JsonNode.Parse(plan.Output)!;
        result["mode"]!.GetValue<string>().ShouldBe("paths");
        result["equal"]!.GetValue<bool>().ShouldBeTrue();
        result["differingPaths"]!.AsArray().ShouldBeEmpty();
        var verifyRun = await AppConfigRunner.Run("verify", Desired, Current, Paths);
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_path_that_differs_is_named_by_plan_with_exit_zero_and_by_verify_with_exit_one_and_no_value_is_printed()
    {
        // Arrange
        var changed = Current.Replace("\"host_ips\": [\"0.0.0.0\"], \"port_number\": 3000", "\"host_ips\": [\"::\"], \"port_number\": 3000", StringComparison.Ordinal);

        // Act
        var plan = await AppConfigRunner.Run("plan", Desired, changed, Paths);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldSucceed();
        JsonNode.Parse(plan.Output)!["differingPaths"]!.AsArray().Select(path => path!.GetValue<string>()).ToArray().ShouldBe(["network.web_port.host_ips"]);
        var verify = await AppConfigRunner.Run("verify", Desired, changed, Paths);
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(1);
        verify.Error.ShouldContain("FAIL network.web_port.host_ips: values differ", StringComparison.Ordinal);
        verify.Output.ShouldContain("OK network.ssh_port.host_ips: equal", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_missing_on_either_side_is_a_difference_that_says_which_side()
    {
        // Act
        var desired = await AppConfigRunner.Run("verify", """{"network": {}}""", Current, Paths);

        // Assert
        desired.ShouldNotLeakSecrets();
        desired.Error.ShouldContain("FAIL network.web_port.host_ips: desired: missing key at network.web_port", StringComparison.Ordinal);
        var live = await AppConfigRunner.Run("verify", Desired, """{"network": {}}""", Paths);
        live.ShouldNotLeakSecrets();
        live.Error.ShouldContain("FAIL network.web_port.host_ips: live: missing key at network.web_port", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Indexes_are_written_after_the_name_they_follow_and_a_path_can_start_with_one()
    {
        // Arrange
        var plan = await AppConfigRunner.Run("plan", """{"ports": [{"a": 1}]}""", """{"ports": [{"a": 2}]}""", """[["ports", 0, "a"], ["ports", 3], ["ports", "x"]]""");
        plan.ShouldNotLeakSecrets();

        // Act
        var result = JsonNode.Parse(plan.Output)!;

        // Assert
        result["differingPaths"]!.AsArray().Select(path => path!.GetValue<string>()).ToArray().ShouldBe(["ports[0].a", "ports[3]", "ports.x"]);
        var comparisons = result["comparisons"]!.AsArray();
        comparisons[1]!["desiredError"]!.GetValue<string>().ShouldBe("list index out of range at ports.3");
        comparisons[2]!["currentError"]!.GetValue<string>().ShouldBe("expected mapping at ports");
        var root = await AppConfigRunner.Run("plan", """[{"a": 1}]""", """[{"a": 1}]""", """[[0, "a"]]""");
        root.ShouldNotLeakSecrets();
        JsonNode.Parse(root.Output)!["comparisons"]![0]!["pathString"]!.GetValue<string>().ShouldBe("[0].a");
    }

    [Fact]
    public async Task Without_paths_whole_documents_are_compared_and_the_result_says_so()
    {
        // Act
        var plan = await AppConfigRunner.Run("plan", Desired, Current, null);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldSucceed();
        JsonNode.Parse(plan.Output)!["mode"]!.GetValue<string>().ShouldBe("full");
        JsonNode.Parse(plan.Output)!["equal"]!.GetValue<bool>().ShouldBeFalse();
        var verifyRun = await AppConfigRunner.Run("verify", Desired, Current, null);
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Error.ShouldContain("FAIL whole documents differ", StringComparison.Ordinal);
        var secondVerifyRun = await AppConfigRunner.Run("verify", Desired, Desired, "[]");
        secondVerifyRun.ShouldNotLeakSecrets();
        secondVerifyRun.Output.ShouldContain("OK whole documents are equal", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}", "[{}]", "Every path must be a list of names and whole numbers.")]
    [InlineData("{}", "[[true]]", "Every path must be a list of names and whole numbers.")]
    [InlineData("{}", "{}", "The paths must be a list.")]
    public async Task A_paths_file_of_the_wrong_shape_is_refused(string document, string paths, string message)
    {
        // Act
        var result = await AppConfigRunner.Run("plan", document, document, paths);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Invalid app configuration input: " + message, StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_input_that_is_not_JSON_or_does_not_exist_is_refused_without_a_path()
    {
        // Act
        var invalid = await AppConfigRunner.Run("verify", "{", "{}", null);

        // Assert
        invalid.ShouldNotLeakSecrets();
        invalid.ExitCode.ShouldBe(2);
        invalid.Error.ShouldContain("Invalid app configuration input: The file is not JSON with unique property names.", StringComparison.Ordinal);
        var missing = await Invoke("app-config", "plan", "--desired", "private-absent.json", "--current", "private-absent.json");
        missing.ExitCode.ShouldBe(2);
        missing.Error.ShouldContain("Invalid app configuration input: The file cannot be read.", StringComparison.Ordinal);
        missing.Error.ShouldNotContain("private-absent", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_input_larger_than_eight_mebibytes_is_refused()
    {
        // Act
        var result = await AppConfigRunner.Run("plan", "[\"" + new string('x', 8 * 1024 * 1024) + "\"]", "{}", null);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("The file is larger than 8 MiB.", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_input_that_is_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Join(directory.Path, "real.json"), "{}", TestContext.Current.CancellationToken);
        File.CreateSymbolicLink(Path.Join(directory.Path, "linked.json"), Path.Join(directory.Path, "real.json"));

        // Act
        var result = await Invoke("app-config", "plan", "--desired", Path.Join(directory.Path, "linked.json"), "--current", Path.Join(directory.Path, "real.json"));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("The file is a symbolic link, which is not followed.", StringComparison.Ordinal);
    }

}
