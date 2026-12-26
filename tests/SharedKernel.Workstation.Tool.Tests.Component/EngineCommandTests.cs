namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests which end of the connection the <c>engine</c> commands serve, and what they print.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class EngineCommandTests
{
    private const string Section = """ "engine": { "connection": "example", "port": 24443, "clientName": "example-client", "distribution": "Example" } """;

    [LinuxTheory]
    [InlineData(true, "SharedKernel.Workstation/engine/key.pem")]
    [InlineData(false, ".config/sharedkernel-workstation/engine/server-key.pem")]
    public async Task An_identity_from_standard_input_is_installed_and_never_printed(bool isWindows, string file)
    {
        // Arrange
        var document = EngineDocument.Create(isWindows);
        using WorkstationHarness harness = new(Section) { IsWindows = isWindows, Input = document.ToJsonString() };

        // Act
        var run = await harness.Run("engine", "identity", "apply");

        // Assert
        run.ShouldSucceed();
        var installed = await File.ReadAllTextAsync(Path.Join(harness.Root, file), TestContext.Current.CancellationToken);
        installed.Trim().ShouldBe(document["privateKey"]!.GetValue<string>());
        run.Output.ShouldNotContain("BEGIN", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_identity_of_the_other_end_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = EngineDocument.Create(isClient: true).ToJsonString() };

        // Act
        var run = await harness.Run("engine", "identity", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The document of the engine identity must have the role server on this host.");
    }

    [LinuxTheory]
    [InlineData(true, "has no client identity")]
    [InlineData(false, "")]
    public async Task Without_an_identity_the_engine_exits_2_and_changes_nothing(bool isWindows, string reason)
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "Example\n")) { IsWindows = isWindows };

        // Act
        var run = await harness.Run("engine", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldStartWith("engine: ", StringComparison.Ordinal);
        run.Error.ShouldContain(reason, StringComparison.Ordinal);
        harness.Commands.ShouldNotContain(static command => command.Contains("add", StringComparison.Ordinal) || command.Contains("restart", StringComparison.Ordinal));
    }
}
