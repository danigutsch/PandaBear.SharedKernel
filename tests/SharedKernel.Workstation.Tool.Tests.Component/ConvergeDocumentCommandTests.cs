using System.Runtime.Versioning;
using SharedKernel.Secrets;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests how <c>converge</c> reads, verifies, and decrypts the documents of its sections.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeDocumentCommandTests : IDisposable
{
    private const string Device = "--device";
    private const string Desk = "example-desk";
    private readonly ConvergeScenario _host = new(EncryptedDocuments.Sections, EncryptedDocuments.Declaration, HomeFiles, Dconf);
    private readonly EncryptedDocuments _documents;

    /// <summary>Creates a host with encrypted documents.</summary>
    public ConvergeDocumentCommandTests() => _documents = new EncryptedDocuments(_host.Harness);

    private string PrivateFile => Path.Join(_host.Harness.Root, "new/token");

    [LinuxFact]
    public async Task A_plan_verifies_the_documents_and_never_starts_the_program_that_decrypts()
    {
        // Arrange
        var starts = 0;
        _host.Harness.FindSops = () =>
        {
            starts++;
            return _documents.Sops;
        };

        // Act
        var run = await _host.Plan(Device, Desk);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        Outcomes(run).ShouldBe([
            "private-files: not compared, needs the document", "ssh-client: not compared, needs the document",
            "authorized-keys: not compared, needs the document", "home-files: differs", "dconf: differs"]);
        starts.ShouldBe(0);
        _documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_apply_decrypts_each_file_once_delivers_and_prints_no_value()
    {
        // Act
        var apply = await _host.Apply([Device, Desk, .. _documents.Identity]);
        var plan = await _host.Plan(Device, Desk);

        // Assert
        apply.ShouldSucceedQuietly();
        Outcomes(apply).ShouldBe(["private-files: applied", "ssh-client: applied", "authorized-keys: applied", "home-files: applied", "dconf: applied"]);
        var delivered = await File.ReadAllTextAsync(PrivateFile, TestContext.Current.CancellationToken);
        delivered.ShouldBe(EncryptedDocuments.Secret);
        apply.Output.ShouldNotContain(EncryptedDocuments.Secret, StringComparison.Ordinal);
        _documents.Sops.Files.Count.ShouldBe(2);
        _documents.Decrypted.ShouldAllSatisfy(static decrypted => decrypted.IsDisposed.ShouldBeTrue());
        Outcomes(plan)[0].ShouldBe("private-files: matches");
    }

    [LinuxFact]
    public async Task Decrypted_text_reaches_no_argument_and_no_other_file()
    {
        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldSucceedQuietly();
        _host.Harness.Commands.ShouldAllSatisfy(static command => command.ShouldNotContain(EncryptedDocuments.Secret, StringComparison.Ordinal));
        _host.Harness.Runner.Runs.ShouldAllSatisfy(static start => start.StartInfo.Environment.Values.ShouldNotContain(EncryptedDocuments.Secret));
        Directory.EnumerateFiles(_host.Harness.Root, "*", SearchOption.AllDirectories)
            .Where(static file => File.ReadAllText(file).Contains(EncryptedDocuments.Secret, StringComparison.Ordinal))
            .ShouldBe([PrivateFile]);
    }

    [LinuxTheory]
    [InlineData("identity", "no identity matched")]
    [InlineData("recipients", "The file does not carry exactly the recipients of its creation rule")]
    [InlineData("changed", "hosts/example.sops.json: The file changed while the documents were decrypted.")]
    [InlineData("missing", "hosts/example.sops.json: The file does not exist in this spelling.")]
    [InlineData("member", "hosts/example.sops.json: The decrypted document has no member sshHosts.")]
    [InlineData("invalid", "The document of sshClient is not valid:")]
    public async Task A_document_that_is_refused_changes_nothing_and_exits_2(string problem, string message)
    {
        // Arrange
        _documents.Break(problem);

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, message);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldNotContain(EncryptedDocuments.Secret, StringComparison.Ordinal);
        PrivateFile.ShouldNotExistAsFile();
        _host.HomeFile.ShouldNotExistAsFile();
        _host.Harness.Commands.ShouldBeEmpty();
        _documents.Decrypted.ShouldAllSatisfy(static decrypted => decrypted.IsDisposed.ShouldBeTrue());
    }

    [LinuxFact]
    public async Task A_file_with_other_recipients_stops_before_any_file_is_decrypted()
    {
        // Arrange
        _documents.WriteForOtherRecipients(EncryptedDocuments.Keys);

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, EncryptedDocuments.Keys);
        _documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Untrusted_secrets_rules_stop_the_run_before_any_observation(string mode)
    {
        // Arrange
        File.SetUnixFileMode(
            Path.Join(_host.Harness.Root, SecretsConfigurationFile.RelativePath), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite);
        string[] identity = mode == "apply" ? _documents.Identity : [];

        // Act
        var run = await _host.Harness.Run(["converge", mode, Device, Desk, .. identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-secrets.json decides who can read a secret");
        run.Output.ShouldBe(string.Empty);
        _host.Harness.Commands.ShouldBeEmpty();
        _documents.Sops.Files.ShouldBeEmpty();
        _host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task Keys_for_another_device_are_refused_and_change_nothing()
    {
        // Act
        var run = await _host.Apply([Device, "example-lap", .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The document of authorizedKeys is for another device than --device names.");
        PrivateFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData("", "Name the age identity file with --identity.")]
    [InlineData("identity.txt", "--identity: Identity file path must be absolute.")]
    public async Task An_apply_needs_an_absolute_identity_file(string identity, string message)
    {
        // Arrange
        string[] options = string.IsNullOrEmpty(identity) ? [] : ["--identity", identity];

        // Act
        var run = await _host.Apply([Device, Desk, .. options]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, message);
        PrivateFile.ShouldNotExistAsFile();
        _documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_encrypted_files_can_have_their_own_root()
    {
        // Arrange
        using ConvergeScenario host = new(EncryptedDocuments.Sections, EncryptedDocuments.Declaration);
        EncryptedDocuments documents = new(host.Harness, "secrets");

        // Act
        var run = await host.Apply([Device, Desk, "--secrets-root", "secrets", .. documents.Identity]);

        // Assert
        run.ShouldSucceedQuietly();
        Outcomes(run).ShouldBe(["private-files: applied", "ssh-client: applied", "authorized-keys: applied"]);
    }

    [LinuxFact]
    public async Task A_cancellation_while_a_file_is_decrypted_leaves_no_decrypted_text()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        _documents.Decrypting = () =>
        {
            if (_documents.Decrypted.Count > 0)
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }
        };

        // Act
        var exception = await Record.ExceptionAsync(
            async () => await _host.Harness.Run(cancellation.Token, ["converge", "apply", Device, Desk, .. _documents.Identity]));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        _documents.Decrypted.ShouldHaveSingleItem().IsDisposed.ShouldBeTrue();
        PrivateFile.ShouldNotExistAsFile();
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();
}
