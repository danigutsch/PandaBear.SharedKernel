using System.Runtime.Versioning;
using System.Text;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Runs <c>recipients update</c>, <c>rotate</c>, and <c>edit</c> against the real age, age-keygen, and sops with throwaway keys.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RealProgramsUpdateRotateAndEditTests
{
    private const string File = "secrets/app.sops.yaml";

    [RealProgramsFact]
    public async Task A_rule_change_is_applied_by_update_and_a_removal_is_completed_by_rotate()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var runner = new SystemToolRunner();
        var keys = Directory.CreateDirectory(repository.PathOf("keys")).FullName;
        var identityA = Path.Combine(keys, "a.txt");
        var identityB = Path.Combine(keys, "b.txt");
        var keygenA = await repository.RunInstalled(runner, "keygen", "--output", identityA, "--force");
        var recipientA = RealPrograms.RecipientFrom(keygenA.Output);
        var keygenB = await repository.RunInstalled(runner, "keygen", "--output", identityB, "--force");
        var recipientB = RealPrograms.RecipientFrom(keygenB.Output);
        var configuration = Path.Combine(repository.Root, ".config", "sharedkernel-secrets.json");
        Directory.CreateDirectory(Path.GetDirectoryName(configuration)!);
        await System.IO.File.WriteAllTextAsync(configuration, TestRecipients.Config(1, recipientA), TestContext.Current.CancellationToken);
        var encrypt = await repository.RunInstalledWithInput(runner, Encoding.UTF8.GetBytes("db:\n  password: hunter2\n"), "encrypt", File, "--force");

        // Act
        await System.IO.File.WriteAllTextAsync(configuration, TestRecipients.Config(2, recipientA, recipientB), TestContext.Current.CancellationToken);
        var added = await repository.RunInstalled(runner, "recipients", "update", File, "--identity", identityA, "--force");
        var verifyAdded = await repository.RunInstalled(runner, "verify");
        var readByB = await repository.RunInstalled(runner, "decrypt", File + "#db.password", "--identity", identityB);
        await System.IO.File.WriteAllTextAsync(configuration, TestRecipients.Config(1, recipientB), TestContext.Current.CancellationToken);
        var preview = await repository.RunInstalled(runner, "rotate", File);
        var rotated = await repository.RunInstalled(runner, "rotate", File, "--identity", identityB, "--force");
        var verifyRotated = await repository.RunInstalled(runner, "verify");
        var readByA = await repository.RunInstalled(runner, "decrypt", File, "--identity", identityA);
        var stillReadByB = await repository.RunInstalled(runner, "decrypt", File + "#db.password", "--identity", identityB);

        // Assert
        encrypt.ShouldSucceed();
        added.ShouldSucceed();
        added.Output.ShouldContain($"add recipient {recipientB}", StringComparison.Ordinal);
        verifyAdded.ShouldSucceed();
        Encoding.UTF8.GetString(readByB.Plaintext).ShouldBe("hunter2");
        preview.Output.ShouldContain($"remove recipient {recipientA}", StringComparison.Ordinal);
        rotated.ShouldSucceed();
        verifyRotated.ShouldSucceed();
        readByA.ExitCode.ShouldBe(2);
        readByA.Plaintext.ShouldBeEmpty();
        Encoding.UTF8.GetString(stillReadByB.Plaintext).ShouldBe("hunter2");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.EditAvailable), Skip = RealPrograms.EditUnavailableReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task Edit_saves_through_real_sops_and_leaves_no_plaintext_in_the_temporary_root()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        using var memory = MemoryRoot.Create();
        var runner = new SystemToolRunner();
        var identity = repository.PathOf("a.txt");
        var keygen = await repository.RunInstalled(runner, "keygen", "--output", identity, "--force");
        var recipient = RealPrograms.RecipientFrom(keygen.Output);
        Directory.CreateDirectory(repository.PathOf(".config"));
        await System.IO.File.WriteAllTextAsync(Path.Combine(repository.Root, ".config", "sharedkernel-secrets.json"), TestRecipients.Config(1, recipient), TestContext.Current.CancellationToken);
        await repository.RunInstalledWithInput(runner, Encoding.UTF8.GetBytes("db:\n  password: hunter2\n"), "encrypt", File, "--force");
        var editor = repository.PathOf("editor.sh");
        await System.IO.File.WriteAllTextAsync(editor, "#!/bin/sh\nsed -i 's/hunter2/correct-horse/' \"$1\"\n", TestContext.Current.CancellationToken);
        System.IO.File.SetUnixFileMode(editor, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var variables = new Dictionary<string, string> { ["EDITOR"] = editor, ["XDG_RUNTIME_DIR"] = memory.Path, ["SOPS_AGE_KEY_FILE"] = identity };

        // Act
        var edit = await RunInTerminal(repository.Root, runner, RealPrograms.Find, variables, "edit", File);
        var value = await Run(repository.Root, runner, RealPrograms.Find, null, variables, "decrypt", File + "#db.password");
        var verify = await repository.RunInstalled(runner, "verify");

        // Assert
        edit.ShouldSucceed();
        edit.Output.ShouldBe($"{File}: saved.\n");
        Encoding.UTF8.GetString(value.Plaintext).ShouldBe("correct-horse");
        verify.ShouldSucceed();
        Directory.EnumerateFileSystemEntries(memory.Path, "*", SearchOption.AllDirectories).ShouldBeEmpty();
        var saved = await repository.Read(File);
        saved.ShouldNotContain("correct-horse", StringComparison.Ordinal);
    }
}
