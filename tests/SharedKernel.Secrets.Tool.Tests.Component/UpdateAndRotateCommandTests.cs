using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>recipients update</c> and <c>rotate</c> with a fake sops: previews by default, and with <c>--force</c> a checked, atomic replacement.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class UpdateAndRotateCommandTests
{
    private const string File = "secrets/app.sops.yaml";


    [Fact]
    public async Task Update_previews_the_recipients_it_would_add_and_remove_and_starts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var original = TestRecipients.Yaml([TestRecipients.First, TestRecipients.Third]);
        repository.Write(File, original);
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await Run(repository.Root, runner, "recipients", "update", File);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"{File}: add recipient {TestRecipients.Second}", StringComparison.Ordinal);
        run.Output.ShouldContain($"{File}: remove recipient {TestRecipients.Third}", StringComparison.Ordinal);
        run.Output.ShouldContain("Preview: nothing was written.", StringComparison.Ordinal);
        runner.Requests.ShouldBeEmpty();
        var contents = await repository.Read(File);
        contents.ShouldBe(original);
    }

    [Fact]
    public async Task Update_of_a_consistent_file_has_nothing_to_do()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));

        // Act
        var run = await Run(repository.Root, "recipients", "update", File);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("labels already consistent with the rule; nothing to update.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_with_force_replaces_the_file_with_the_checked_new_version_and_suggests_rotating()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First, TestRecipients.Third]));
        var updated = TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]);
        var runner = new ScriptedToolRunner(request =>
        {
            System.IO.File.WriteAllText(request.Arguments[^1], updated);
            return ScriptedToolRunner.Result(0, string.Empty);
        });

        // Act
        var run = await Run(repository.Root, runner, "recipients", "update", File, "--identity", "/keys/id.txt", "--force");

        // Assert
        run.ShouldSucceed();
        var contents = await repository.Read(File);
        contents.ShouldBe(updated);
        runner.Requests.ShouldHaveSingleItem().Arguments[2].ShouldBe("updatekeys");
        run.Output.ShouldContain("recipients updated; the data key is unchanged.", StringComparison.Ordinal);
        run.Output.ShouldContain($"run 'rotate {File}'", StringComparison.Ordinal);
        Directory.EnumerateFiles(repository.PathOf("secrets")).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_new_version_without_exactly_the_rules_recipients_is_never_written()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var original = TestRecipients.Yaml([TestRecipients.First]);
        repository.Write(File, original);
        var runner = new ScriptedToolRunner(request =>
        {
            System.IO.File.WriteAllText(request.Arguments[^1], TestRecipients.Yaml([TestRecipients.First, TestRecipients.Third]));
            return ScriptedToolRunner.Result(0, string.Empty);
        });

        // Act
        var run = await Run(repository.Root, runner, "recipients", "update", File, "--identity", "/keys/id.txt", "--force");

        // Assert
        run.ShouldFail(2, "does not carry exactly the rule's recipients");
        var contents = await repository.Read(File);
        contents.ShouldBe(original);
    }

    [Fact]
    public async Task Update_with_force_but_no_identity_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First]));

        // Act
        var run = await Run(repository.Root, "recipients", "update", File, "--force");

        // Assert
        run.ShouldFail(2, "No identity file");
    }

    [Fact]
    public async Task A_weakened_file_is_refused_because_sops_would_keep_the_weakening()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First], "    unencrypted_regex: ^password$\n"));

        // Act
        var update = await Run(repository.Root, "recipients", "update", File);
        var rotate = await Run(repository.Root, "rotate", File);

        // Assert
        update.ShouldFail(2, "weakened");
        rotate.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Rotate_previews_by_default_and_with_force_writes_the_rotated_version()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        var rotated = TestRecipients.Yaml([TestRecipients.Second, TestRecipients.First], dataLines: "rotated: " + TestRecipients.Encrypted + "\n");
        var runner = ScriptedToolRunner.Succeeding(rotated);

        // Act
        var preview = await Run(repository.Root, ScriptedToolRunner.Unused(), "rotate", File);
        var forced = await Run(repository.Root, runner, ResolveAll, null, new Dictionary<string, string> { ["SOPS_AGE_KEY_FILE"] = "/keys/id.txt" }, "rotate", File, "--force");

        // Assert
        preview.ShouldSucceed();
        preview.Output.ShouldContain("a new data key for the 2 recipients of its rule", StringComparison.Ordinal);
        preview.Output.ShouldContain("Preview: nothing was written.", StringComparison.Ordinal);
        forced.ShouldSucceed();
        forced.Output.ShouldContain($"{File}: rotated.", StringComparison.Ordinal);
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["--config", "/dev/null", "rotate", "--input-type", "yaml", "--output-type", "yaml", Path.Combine(request.WorkingDirectory!, "document.sops.yaml")]);
        var contents = await repository.Read(File);
        contents.ShouldBe(rotated);
    }

    [Fact]
    public async Task A_failed_rotation_writes_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var original = TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]);
        repository.Write(File, original);

        // Act
        var run = await Run(repository.Root, ScriptedToolRunner.Failing(128, "Failed to get the data key"), "rotate", File, "--identity", "/keys/id.txt", "--force");

        // Assert
        run.ShouldFail(2, "sops exited with code 128");
        run.Error.ShouldContain("Nothing was written.", StringComparison.Ordinal);
        var contents = await repository.Read(File);
        contents.ShouldBe(original);
    }

    [Fact]
    public async Task Rotate_refuses_a_file_with_a_non_age_key_holder_before_running_sops()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/vault.sops.json", TestRecipients.Json([TestRecipients.First, TestRecipients.Second], ",\"hc_vault\":[{\"vault_address\":\"https://v\"}]"));
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await Run(repository.Root, runner, "rotate", "secrets/vault.sops.json", "--identity", "/keys/id.txt", "--force");

        // Assert
        run.ShouldFail(2, "run 'recipients update secrets/vault.sops.json' first");
        run.Output.ShouldNotContain("remove non-age key holder", StringComparison.Ordinal);
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_fifo_named_like_a_sops_file_does_not_hang_the_rewriting_commands()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        Directory.CreateDirectory(repository.PathOf("secrets"));
        using var made = await new SystemToolRunner().Run(new ToolRequest("/usr/bin/mkfifo", [Path.Combine(repository.Root, File)]), TestContext.Current.CancellationToken);

        // Act
        var update = await Run(repository.Root, "recipients", "update", File).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var rotate = await Run(repository.Root, "rotate", File).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // Assert
        made.ExitCode.ShouldBe(0);
        update.ShouldFail(2, "cannot be read");
        rotate.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task The_previews_of_update_and_rotate_need_no_sops()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write(File, TestRecipients.Yaml([TestRecipients.First, TestRecipients.Third]));

        // Act
        var update = await Run(repository.Root, ScriptedToolRunner.Unused(), ResolveNone, null, null, "recipients", "update", File);
        var rotate = await Run(repository.Root, ScriptedToolRunner.Unused(), ResolveNone, null, null, "rotate", File);

        // Assert
        update.ShouldSucceed();
        update.Output.ShouldContain($"remove recipient {TestRecipients.Third}", StringComparison.Ordinal);
        rotate.ShouldSucceed();
        rotate.Output.ShouldContain("Preview: nothing was written.", StringComparison.Ordinal);
    }
}
