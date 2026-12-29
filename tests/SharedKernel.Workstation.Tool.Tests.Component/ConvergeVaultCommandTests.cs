using System.Runtime.Versioning;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;
using SharedKernel.Workstation.Tests.Unit;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests how <c>converge</c> reads the documents of its sections from vault items.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeVaultCommandTests : IDisposable
{
    private const string Declaration = """
        "documents": {
          "privateFiles": { "vaultItem": "files (desk)" },
          "sshClient": { "vaultItem": "hosts" },
          "authorizedKeys": { "vaultItem": "keys" }
        }
        """;

    private readonly ConvergeScenario _host = new(EncryptedDocuments.Sections, Declaration, HomeFiles);
    private readonly FakeVault _vault = new()
    {
        Items =
        {
            ("files (desk)", $$"""{ "token": "{{EncryptedDocuments.Secret}}" }"""),
            ("hosts", $$"""{ "version": 1, "hosts": [{ "alias": "example", "ed25519HostKeys": ["{{SshKeys.Ed25519(1)}}"] }] }"""),
            ("keys", $$"""{ "version": 1, "device": "example-desk", "authorizedKeys": ["ssh-ed25519 {{SshKeys.Ed25519(2)}} example"] }"""),
        },
    };

    /// <summary>Creates a host whose account has a vault and no encrypted file.</summary>
    public ConvergeVaultCommandTests()
    {
        _host.Harness.Vault = _vault;
        _host.Harness.Write(VaultConfiguration.RelativePath, """{ "version": 1, "program": "~/.cargo/bin/rbw" }""");
    }

    private string PrivateFile => Path.Join(_host.Harness.Root, "new/token");

    [LinuxFact]
    public async Task An_apply_on_an_empty_home_delivers_and_a_plan_compares_the_values()
    {
        // Act
        var before = await _host.Plan("--device", "example-desk");
        var apply = await _host.Apply("--device", "example-desk");
        var after = await _host.Plan("--device", "example-desk");

        // Assert
        Outcomes(before).ShouldBe(["private-files: differs", "ssh-client: differs", "authorized-keys: differs", "home-files: differs"]);
        apply.ShouldSucceedQuietly();
        Outcomes(apply).ShouldBe(["private-files: applied", "ssh-client: applied", "authorized-keys: applied", "home-files: applied"]);
        var delivered = await File.ReadAllTextAsync(PrivateFile, TestContext.Current.CancellationToken);
        delivered.ShouldBe(EncryptedDocuments.Secret);
        after.ExitCode.ShouldBe(ToolExitCodes.Success, after.Error);
        string[] printed = [before.Output, before.Error, apply.Output, after.Output];
        printed.ShouldAllSatisfy(static text => text.ShouldNotContain(EncryptedDocuments.Secret, StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_plan_sees_that_a_vault_item_changed_after_its_delivery()
    {
        // Arrange
        var apply = await _host.Apply("--device", "example-desk");
        apply.ShouldSucceedQuietly();
        _vault.Items[0] = (_vault.Items[0].Name, """{ "token": "changed" }""");

        // Act
        var plan = await _host.Plan("--device", "example-desk");

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed, plan.Error);
        Outcomes(plan)[0].ShouldBe("private-files: differs");
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_locked_vault_changes_nothing_and_has_its_own_exit_code(string mode)
    {
        // Arrange
        _vault.IsLocked = true;

        // Act
        var run = await _host.Harness.Run("converge", mode, "--device", "example-desk");

        // Assert
        run.ShouldFail(3, "The vault is locked, or its agent does not run. Unlock it");
        run.Output.ShouldBe(string.Empty);
        _vault.Commands.ShouldBe(["unlocked"]);
        _host.HomeFile.ShouldNotExistAsFile();
        PrivateFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task A_process_with_administrator_rights_never_asks_the_vault()
    {
        // Arrange
        _host.Harness.IsElevated = true;

        // Act
        var run = await _host.Plan("--device", "example-desk");

        // Assert
        run.Error.ShouldContain("private-files: The section reads a private document", StringComparison.Ordinal);
        _vault.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Vault_items_without_the_file_of_the_vault_are_refused()
    {
        // Arrange
        File.Delete(Path.Join(_host.Harness.Root, VaultConfiguration.RelativePath));

        // Act
        var run = await _host.Apply("--device", "example-desk");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-vault.json does not exist.");
        _vault.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_whole_item_gives_git_its_credential()
    {
        // Arrange
        var kept = Path.Join(_host.Harness.Root, "kept");
        _host.Harness.Write(".gitconfig", $"[credential]\n\thelper =\n\thelper = store --file {kept}\n");
        _host.Harness.Configure("""
            "gitCredentials": { "receipt": "credentials-receipt", "credentials": [{ "address": "https://forge.example.invalid", "userName": "someone", "member": "data.password" }] },
            "documents": { "gitCredentials": { "vaultItem": "login", "wholeItem": true } }
            """);
        _vault.Items.Add(("login", EncryptedDocuments.Secret));

        // Act
        var run = await _host.Apply();

        // Assert
        run.ShouldSucceedQuietly();
        var credential = await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken);
        credential.ShouldBe($"https://someone:{EncryptedDocuments.Secret}@forge.example.invalid\n");
    }

    [LinuxFact]
    public async Task A_plan_lists_the_credential_when_the_home_files_declare_the_helper_that_is_missing()
    {
        // Arrange
        _host.Harness.Write("git/helper", "[credential \"https://forge.example.invalid\"]\n\thelper = /bin/sh\n");
        _host.Harness.Write("git/reset", "[credential \"https://forge.example.invalid\"]\n\thelper =\n");
        _host.Harness.Write("git/defaults", "[core]\n\tautocrlf = false\n");
        _host.Harness.Configure("""
            "homeFiles": {
              "git": { "recovery": ".recovery", "defaults": "defaults", "identity": "identity", "credentials": [{ "address": "https://forge.example.invalid", "helper": "new/helper", "reset": "new/reset" }] },
              "files": [{ "source": "git/helper", "target": "new/helper", "kind": "git-credential" }, { "source": "git/reset", "target": "new/reset", "kind": "managed" }, { "source": "git/defaults", "target": "defaults", "kind": "managed" }, { "source": "git/defaults", "target": ".config/git/config", "kind": "git-home" }]
            },
            "gitCredentials": { "receipt": "credentials-receipt", "credentials": [{ "address": "https://forge.example.invalid", "userName": "someone", "member": "data.password" }] },
            "documents": { "gitCredentials": { "vaultItem": "login", "wholeItem": true } }
            """);
        _vault.Items.Add(("login", EncryptedDocuments.Secret));

        // Act
        var run = await _host.Plan();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        Outcomes(run).ShouldBe(["home-files: differs", "git-credentials: differs"]);
        run.Output.ShouldContain("when home-files has installed the credential helper", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_vault_item_for_another_device_is_refused(string mode)
    {
        // Act
        var run = await _host.Harness.Run("converge", mode, "--device", "other-desk");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The document of authorizedKeys is for another device");
        PrivateFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task An_encrypted_file_and_a_vault_item_are_each_read_their_own_way()
    {
        // Arrange
        var documents = EncryptedDocuments.BesideVault(_host.Harness);

        // Act
        var plan = await _host.Plan();
        var decryptedByPlan = documents.Sops.Files.Count;
        var apply = await _host.Apply([.. documents.Identity]);

        // Assert
        Outcomes(plan).ShouldBe(["private-files: differs", "ssh-client: not compared, needs the document"]);
        decryptedByPlan.ShouldBe(0);
        apply.ShouldSucceedQuietly();
        Outcomes(apply).ShouldBe(["private-files: applied", "ssh-client: applied"]);
        documents.Sops.Files.Count.ShouldBe(1);
    }

    [LinuxFact]
    public async Task A_locked_vault_stops_before_any_file_is_decrypted()
    {
        // Arrange
        var documents = EncryptedDocuments.BesideVault(_host.Harness);
        _vault.IsLocked = true;

        // Act
        var run = await _host.Apply([.. documents.Identity]);

        // Assert
        run.ShouldFail(3, "The vault is locked");
        documents.Sops.Files.ShouldBeEmpty();
        PrivateFile.ShouldNotExistAsFile();
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();
}
