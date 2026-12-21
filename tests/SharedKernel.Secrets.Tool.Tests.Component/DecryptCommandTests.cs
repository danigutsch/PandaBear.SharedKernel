using System.Text;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>decrypt</c> with a fake sops: standard output only unless <c>--output</c> and <c>--force</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class DecryptCommandTests
{
    [Fact]
    public async Task The_plaintext_goes_to_standard_output_exactly_and_nothing_else_does()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Succeeding("db:\n  password: hunter2\n");

        // Act
        var run = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt");

        // Assert
        run.ShouldSucceed();
        Encoding.UTF8.GetString(run.Plaintext).ShouldBe("db:\n  password: hunter2\n");
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe(string.Empty);
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["--config", "/dev/null", "decrypt", repository.PathOf("secrets/app.sops.yaml")]);
        request.Environment.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["HOME", "SOPS_AGE_KEY_FILE"]);
        request.Environment["SOPS_AGE_KEY_FILE"].ShouldBe("/keys/id.txt");
    }

    [Fact]
    public async Task A_secret_reference_extracts_one_value()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Succeeding("hunter2");

        // Act
        var run = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml#db.password", "--identity", "/keys/id.txt");

        // Assert
        run.ShouldSucceed();
        Encoding.UTF8.GetString(run.Plaintext).ShouldBe("hunter2");
        runner.Requests.ShouldHaveSingleItem().Arguments.ShouldBe(["--config", "/dev/null", "decrypt", "--extract", "[\"db\"][\"password\"]", repository.PathOf("secrets/app.sops.yaml")]);
    }

    [Fact]
    public async Task The_identity_defaults_to_the_path_in_the_environment_variable()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Succeeding("x");

        // Act
        var run = await Run(repository.Root, runner, ResolveAll, null, new Dictionary<string, string> { ["SOPS_AGE_KEY_FILE"] = "/env/key.txt" }, "decrypt", "secrets/app.sops.yaml", "--root", repository.Root);

        // Assert
        run.ShouldSucceed();
        runner.Requests.ShouldHaveSingleItem().Environment["SOPS_AGE_KEY_FILE"].ShouldBe("/env/key.txt");
    }

    [Fact]
    public async Task No_identity_is_a_failure_that_says_how_to_give_one()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();

        // Act
        var run = await repository.Run("decrypt", "secrets/app.sops.yaml");

        // Assert
        run.ShouldFail(2, "--identity");
        run.Error.ShouldContain("SOPS_AGE_KEY_FILE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Key_material_given_as_the_identity_is_refused_without_echoing_it()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        const string key = FakeKeys.Secret;
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", key);

        // Assert
        run.ShouldFail(2, "never the key itself");
        run.Error.ShouldNotContain("QQQQ", StringComparison.Ordinal);
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Output_without_force_is_refused_and_runs_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Unused();
        var output = "plain.txt";

        // Act
        var run = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", output);

        // Assert
        run.ShouldFail(2, "needs --force");
        runner.Requests.ShouldBeEmpty();
        File.Exists(Path.Combine(repository.Root, output)).ShouldBeFalse();
        run.Plaintext.ShouldBeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Output_with_force_writes_a_new_owner_only_file_and_nothing_to_standard_output()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var output = "plain.txt";

        // Act
        var run = await repository.Run(ScriptedToolRunner.Succeeding("hunter2"), "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", output, "--force");

        // Assert
        run.ShouldSucceed();
        run.Plaintext.ShouldBeEmpty();
        var target = Path.Combine(repository.Root, output);
        var written = await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken);
        written.ShouldBe("hunter2");
        File.GetUnixFileMode(target).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Directory.GetFiles(repository.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray().ShouldBe(["plain.txt"]);
    }

    [Fact]
    public async Task An_existing_output_file_is_never_overwritten()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var output = "plain.txt";
        await File.WriteAllTextAsync(Path.Combine(repository.Root, output), "existing", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.Run(ScriptedToolRunner.Succeeding("hunter2"), "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", output, "--force");

        // Assert
        run.ShouldFail(2, "never overwrites");
        var written = await File.ReadAllTextAsync(Path.Combine(repository.Root, output), TestContext.Current.CancellationToken);
        written.ShouldBe("existing");
        Directory.GetFiles(repository.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray().ShouldBe(["plain.txt"]);
        var visible = run.Output + run.Error;
        visible.ShouldNotContain("hunter2", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../escape.txt")]
    [InlineData("sub/../../escape.txt")]
    [InlineData("/tmp/absolute-escape.txt")]
    [InlineData("a\\b.txt")]
    [InlineData("missing-directory/plain.txt")]
    public async Task An_output_outside_the_root_or_in_a_directory_that_does_not_exist_is_refused_and_sops_is_not_run(string output)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", output, "--force");

        // Assert
        run.ExitCode.ShouldBe(2);
        runner.Requests.ShouldBeEmpty();
        File.Exists(Path.Combine(Path.GetDirectoryName(repository.Root)!, "escape.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_output_through_a_symbolic_link_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        using var elsewhere = new TemporaryDirectory();
        Directory.CreateSymbolicLink(repository.PathOf("linked"), elsewhere.Path);
        File.CreateSymbolicLink(repository.PathOf("link.txt"), Path.Combine(elsewhere.Path, "victim.txt"));
        var runner = ScriptedToolRunner.Succeeding("hunter2");

        // Act
        var throughDirectory = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", "linked/plain.txt", "--force");
        var throughFile = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", "link.txt", "--force");

        // Assert
        throughDirectory.ExitCode.ShouldBe(2);
        throughFile.ExitCode.ShouldBe(2);
        Directory.GetFileSystemEntries(elsewhere.Path).ShouldBeEmpty();
    }


    [Fact]
    public async Task A_file_that_appears_while_decrypting_is_never_overwritten_and_no_temporary_file_is_left()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var target = repository.PathOf("plain.txt");
        var runner = new ScriptedToolRunner(_ =>
        {
            File.WriteAllText(target, "raced");
            return ScriptedToolRunner.Result(0, "hunter2");
        });

        // Act
        var run = await repository.Run(runner, "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--output", "plain.txt", "--force");

        // Assert
        var content = await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken);
        run.ExitCode.ShouldBe(2);
        content.ShouldBe("raced");
        Directory.GetFiles(repository.Root).Select(Path.GetFileName).ToArray().ShouldBe(["plain.txt"]);
    }


    [Fact]
    public async Task A_failing_sops_writes_no_plaintext_and_reports_one_line()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();

        // Act
        var run = await repository.Run(ScriptedToolRunner.Failing(128, "Failed to get the data key"), "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt");

        // Assert
        run.ShouldFail(2, "sops exited with code 128: Failed to get the data key");
        run.Plaintext.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("secrets/app.yaml")]
    [InlineData("../app.sops.yaml")]
    [InlineData("secrets/app.sops.yaml#a..b")]
    public async Task An_invalid_target_is_refused_before_sops_runs(string target)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.Run(runner, "decrypt", target, "--identity", "/keys/id.txt");

        // Assert
        run.ExitCode.ShouldBe(2);
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_sops_is_a_failure()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();

        // Act
        var run = await repository.RunWithoutPrograms("decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt");

        // Assert
        run.ShouldFail(2, "sops was not found on PATH.");
    }
}
