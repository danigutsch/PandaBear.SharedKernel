using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>edit</c> with a fake sops: a terminal, an editor, and a memory-backed private directory that is removed afterwards.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class EditCommandTests
{
    private const string File = "secrets/app.sops.yaml";

    [SharedMemoryFact]
    public async Task Edit_saves_the_new_version_and_removes_the_private_directory()
    {
        // Arrange
        using var memory = MemoryRoot.Create();
        using var repository = SecretsToolScenario.WithOneRecipient();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First]));
        var edited = TestRecipients.Yaml([TestRecipients.First], dataLines: "added: " + TestRecipients.Encrypted + "\n");
        var runner = ScriptedToolRunner.Unused();
        string? privateDirectory = null;
        runner.Attached = request =>
        {
            privateDirectory = request.WorkingDirectory;
            System.IO.File.WriteAllText(request.Arguments[^1], edited);
            return 0;
        };
        var variables = MemoryRoot.Variables(memory.Path);

        // Act
        var run = await RunInTerminal(repository.Root, runner, variables, "edit", File);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe($"{File}: saved.\n");
        var saved = await repository.Read(File);
        saved.ShouldBe(edited);
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Environment["EDITOR"].ShouldBe("'/fake/vim' '-n'");
        request.Environment["TERM"].ShouldBe("xterm-256color");
        request.Environment.ContainsKey("GH_TOKEN").ShouldBeFalse();
        Path.GetDirectoryName(privateDirectory).ShouldBe(memory.Path);
        Directory.EnumerateFileSystemEntries(memory.Path).ShouldBeEmpty();
    }

    [SharedMemoryFact]
    public async Task An_edit_that_changed_nothing_leaves_the_file_alone()
    {
        // Arrange
        using var memory = MemoryRoot.Create();
        using var repository = SecretsToolScenario.WithOneRecipient();
        var original = TestRecipients.Yaml([TestRecipients.First]);
        repository.Write(File, original);
        var runner = ScriptedToolRunner.Unused();
        runner.Attached = static _ => 200;

        // Act
        var run = await RunInTerminal(repository.Root, runner, MemoryRoot.Variables(memory.Path), "edit", File);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe($"{File}: unchanged.\n");
        var kept = await repository.Read(File);
        kept.ShouldBe(original);
        Directory.EnumerateFileSystemEntries(memory.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_without_a_terminal_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First]));

        // Act
        var run = await Run(repository.Root, ScriptedToolRunner.Unused(), ResolveAll, null, MemoryRoot.Variables("/dev/shm"), "edit", File);

        // Assert
        run.ShouldFail(2, "edit needs a terminal");
    }

    [Fact]
    public async Task Edit_without_an_editor_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First]));
        var variables = new Dictionary<string, string> { ["SOPS_AGE_KEY_FILE"] = "/keys/id.txt" };

        // Act
        var run = await RunInTerminal(repository.Root, ScriptedToolRunner.Unused(), variables, "edit", File);

        // Assert
        run.ShouldFail(2, "No editor: set VISUAL or EDITOR.");
    }

    [Fact(SkipType = typeof(FileSystemProbes), SkipUnless = nameof(FileSystemProbes.IsTestOutputOnDisk), Skip = FileSystemProbes.TestOutputNotOnDiskReason)]
    public async Task A_temporary_root_on_a_disk_is_refused_before_anything_is_decrypted()
    {
        // Arrange
        var disk = MemoryRoot.Disk;
        using var repository = SecretsToolScenario.WithOneRecipient();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First]));
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunInTerminal(repository.Root, runner, MemoryRoot.Variables(disk), "edit", File);

        // Assert
        run.ShouldFail(2, "is not on a memory-backed file system");
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_whose_recipients_differ_from_its_rule_must_be_updated_first()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.Second]));
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunInTerminal(repository.Root, runner, MemoryRoot.Variables("/dev/shm"), "edit", File);

        // Assert
        run.ShouldFail(2, $"run 'recipients update {File}' first");
        runner.Requests.ShouldBeEmpty();
    }
}
