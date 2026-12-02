using SharedKernel.Secrets.Sops;
using static SharedKernel.Secrets.Tool.Tests.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests;

/// <summary>Verifies the browser's child command and the public terminal status.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class BrowserEditTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("relative/runtime")]
    public async Task An_invalid_age_identity_is_reported_before_files_or_tools_are_opened(string? runtime)
    {
        using var root = CreateRepository(null);
        var environment = new SecretsEnvironment(root.Path, new ExecutableMap(), ScriptedToolRunner.Unused(),
            () => Stream.Null, () => Stream.Null, name => name == "XDG_RUNTIME_DIR" ? runtime : null, () => true);

        string status = await BrowserEdit.Open(MetadataRepository(root.Path), "private.age", "relative.key", environment, TestContext.Current.CancellationToken);

        status.ShouldContain("absolute", StringComparison.OrdinalIgnoreCase);
        var settings = BrowserEdit.Settings(environment, "profile.sops.json", "/keys/selected", "/tools/editor");
        settings.TemporaryRoot.ShouldBe("/dev/shm");
    }

    [Theory(SkipType = typeof(MemoryRoot), SkipUnless = nameof(MemoryRoot.Available), Skip = "SOPS edits require a memory-backed file system.")]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    public async Task Browser_review_runs_only_the_built_in_editor_with_an_explicit_identity(bool supplyIdentity, int childExit)
    {
        // Arrange
        const string file = "secrets/example.sops.yaml";
        using var root = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        using var memory = MemoryRoot.Create();
        WriteFile(root.Path, file, TestRecipients.Yaml([TestRecipients.First]));
        var variables = MemoryRoot.Variables(memory.Path);
        var runner = ScriptedToolRunner.Unused();
        runner.Attached = _ => childExit;
        var resolver = new ExecutableMap(static name => "/fake/" + name);
        var repository = new SecretsRepository(root.Path, new SecretsPrograms
        {
            Runner = runner,
            ExecutableResolver = resolver,
            Age = static () => throw new InvalidOperationException("This trial opens only SOPS."),
            Sops = () => ProcessSopsTool.Find(runner, resolver),
        });
        var environment = new SecretsEnvironment(root.Path, resolver, runner, () => Stream.Null, () => Stream.Null, variables.GetValueOrDefault, () => true);

        // Act
        string status = await BrowserEdit.Open(repository, file, supplyIdentity ? "/keys/id.txt" : null, environment, TestContext.Current.CancellationToken);

        // Assert
        Directory.EnumerateFileSystemEntries(memory.Path).ShouldBeEmpty();
        if (supplyIdentity)
        {
            var command = runner.Requests.ShouldHaveSingleItem();
            command.Environment["EDITOR"].ShouldContain(BufferEditor.Switch, StringComparison.Ordinal);
            command.Environment["EDITOR"].ShouldNotContain("vim", StringComparison.Ordinal);
            command.Environment.ContainsKey("GH_TOKEN").ShouldBeFalse();
            status.ShouldContain(childExit == 0 ? "Returned from" : "exited with code", StringComparison.Ordinal);
        }
        else
        {
            runner.Requests.ShouldBeEmpty();
            status.ShouldContain("--identity", StringComparison.Ordinal);
        }
    }
}
