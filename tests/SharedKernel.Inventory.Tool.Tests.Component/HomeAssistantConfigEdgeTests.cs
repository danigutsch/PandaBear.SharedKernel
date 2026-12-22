using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the bounds of the configuration inputs and the restart that loses its answer.</summary>
public sealed class HomeAssistantConfigEdgeTests
{
    [Fact]
    public async Task A_restart_whose_answer_is_lost_on_its_way_down_is_the_restart_working()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        HomeAssistantConfigSetup.InStep(f.Appliance.Core);
        f.Appliance.Core.ReplyLost = true;

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f, ingress: false), false, "--restart");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Appliance.Core.RestartCalls.ShouldBe(1);
    }

    [Fact]
    public async Task A_staged_trial_that_is_not_an_object_fails_the_read()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        f.Appliance.Core.MalformedPending = true;

        // Act, Assert
        var planRun = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f));
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Too_many_files_an_oversized_file_and_undecodable_text_are_refused()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var declaration = HomeAssistantConfigSetup.Declaration(f);
        var stage = new[] { "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json") };

        // Act
        await File.WriteAllBytesAsync(Path.Join(f.ConfigDirectory, "broken.yaml"), [0xC3, 0x28], TestContext.Current.CancellationToken);
        var stageRun = await f.Run("config", "stage", declaration, false, stage);

        // Assert
        stageRun.ShouldNotLeakSecrets();
        stageRun.ShouldHaveRevokedEveryGrant();
        stageRun.ExitCode.ShouldBe(2);
        File.Delete(Path.Join(f.ConfigDirectory, "broken.yaml"));

        await File.WriteAllTextAsync(Path.Join(f.ConfigDirectory, "large.yaml"), "large:\n  value: " + new string('x', 300_000) + "\n", TestContext.Current.CancellationToken);
        var secondStageRun = await f.Run("config", "stage", declaration, false, stage);
        secondStageRun.ShouldNotLeakSecrets();
        secondStageRun.ShouldHaveRevokedEveryGrant();
        secondStageRun.ExitCode.ShouldBe(2);
        File.Delete(Path.Join(f.ConfigDirectory, "large.yaml"));

        foreach (var number in Enumerable.Range(0, 65))
        {
            await File.WriteAllTextAsync(Path.Join(f.ConfigDirectory, $"key{number}.yaml"), $"key{number}:\n", TestContext.Current.CancellationToken);
        }

        var thirdStageRun = await f.Run("config", "stage", declaration, false, stage);
        thirdStageRun.ShouldNotLeakSecrets();
        thirdStageRun.ShouldHaveRevokedEveryGrant();
        thirdStageRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_supplied_copy_over_the_limit_is_refused_by_staging_and_by_the_verbs()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var large = await HomeAssistantConfigSetup.Appliance(f, "# " + new string('x', 1_100_000) + "\n");
        var declaration = HomeAssistantConfigSetup.Declaration(f);

        // Act
        var staged = await f.Run("config", "stage", declaration, false, "--current", large, "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json"));

        // Assert
        staged.ShouldNotLeakSecrets();
        staged.ShouldHaveRevokedEveryGrant();
        staged.ExitCode.ShouldBe(2);
        staged.Output.ShouldContain("exceeds the input limit", StringComparison.Ordinal);
        var planRun = await f.Run("config", "plan", declaration, false, "--appliance-configuration", large);
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(2);
        File.Exists(f.Scratch("staged.yaml")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_directory_is_a_failure_before_any_request()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("n: Null\nt: TRUE\nf: FALSE\nlead: .5\nplus: +3\ntrail: 1.\nweird: 1e\nword: .inf\nupper: 1E3\n", """{"n":null,"t":true,"f":false,"lead":0.5,"plus":3,"trail":1,"weird":"1e","word":".inf","upper":1000}""")]
    [InlineData("a: ~\nb: null\nc: NULL\nd: True\ne: false\nf: False\ng: 1e999\nh: -0\ni:\nj: 7\nk: 2.5e3\n", """{"a":null,"b":null,"c":null,"d":true,"e":false,"f":false,"g":"1e999","h":0,"i":null,"j":7,"k":2500}""")]
    public async Task Plain_scalars_follow_the_core_schema_at_its_edges(string body, string expected)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        ArgumentNullException.ThrowIfNull(body);
        await HomeAssistantConfigSetup.Files(f, "http:\n" + string.Concat(body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => "  " + line + "\n")));
        var output = f.Scratch("http.json");

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", f.Scratch("staged.yaml"), "--http-settings-output", output);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        var json = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        json.ShouldBe(expected);
    }

    [Theory]
    [InlineData("backupTarget:\n  name: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\n  server: nas.example.test\n  path: /export/ha")]
    [InlineData("backupTarget:\n  name: ok\n  server: nas.example.test\n  path: /\n    ")]
    [InlineData("configuration:\n  directory: ha-config\n  beginMarker: \"# a b\"\n  endMarker: \"# a\"")]
    [InlineData("configuration:\n  directory: ha-config\n  ingress: https://ha.example.test/#fragment")]
    [InlineData("configuration:\n  directory: ha-config\n  ingress: ha.example.test")]
    [InlineData("configuration:\n  directory: ha-config\n  ingress: http:///path")]
    [InlineData("configuration:\n  directory: ha-config\n  endMarker: not a comment")]
    [InlineData("configuration:\n  directory: ha-config\n  beginMarker: \"# a \"")]
    [InlineData("configuration:\n  directory: ha-config\n  beginMarker: \"# >>> a\"\n  endMarker: \"# >>> a and more\"")]
    public async Task More_unusable_values_are_refused(string section)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("config", "check", f.Declaration(null, null, section));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
        Encoding.UTF8.GetByteCount(result.Output).ShouldBeLessThan(200);
    }
}
