using System.Runtime.Versioning;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests how <c>converge</c> reads, verifies, and decrypts the documents of its sections.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeDocumentCommandTests : IDisposable
{
    private const string Device = "--device";
    private const string Desk = "example-desk";
    private const string AgentHomeFiles = """ "homeFiles": { "files": [{ "source": "agent.json", "target": "new/agent.json", "kind": "json-settings" }] } """;
    private const string AgentSource = """{ "set": { "domains": [{ "$host": "new/token" }] } }""";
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
    [InlineData("no-value", "The document of privateFiles is not valid: new/token: The decrypted document has no member token.")]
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
        _host.Harness.Started.ShouldBeEmpty();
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
            Path.Join(_host.Harness.Root, SecretsConfigurationFile.RelativePath), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherWrite);
        string[] identity = mode == "apply" ? _documents.Identity : [];

        // Act
        var run = await _host.Harness.Run(["converge", mode, Device, Desk, .. identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-secrets.json decides who can read a secret");
        run.Output.ShouldBe(string.Empty);
        _host.Harness.Started.ShouldBeEmpty();
        _documents.Sops.Files.ShouldBeEmpty();
        _host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData("plan", EncryptedDocuments.Hosts, EncryptedDocuments.Hosts)]
    [InlineData("plan", "hosts", "hosts")]
    [InlineData("apply", EncryptedDocuments.Keys, EncryptedDocuments.Keys)]
    [InlineData("apply", "hosts", "hosts")]
    public async Task A_document_that_another_account_can_exchange_stops_the_run_before_the_program_that_decrypts(string mode, string path, string name)
    {
        // Arrange
        var changed = Path.Join(_host.Harness.Root, path);
        File.SetUnixFileMode(changed, File.GetUnixFileMode(changed) | UnixFileMode.OtherWrite);
        string[] identity = mode == "apply" ? _documents.Identity : [];

        // Act
        var run = await _host.Harness.Run(["converge", mode, Device, Desk, .. identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"so {name} must belong to the running account or root, and neither its group nor others may write to it.");
        run.Output.ShouldBe(string.Empty);
        _documents.Sops.Files.ShouldBeEmpty();
        _host.Harness.Started.ShouldBeEmpty();
        PrivateFile.ShouldNotExistAsFile();
        _host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData("shared", "lets others use it")]
    [InlineData("link", "is a symbolic link")]
    [InlineData("missing", "does not exist")]
    [InlineData("directory", "is not a regular file")]
    public async Task An_identity_file_that_is_not_private_stops_the_run_before_the_program_that_decrypts(string kind, string message)
    {
        // Arrange
        _documents.BreakIdentity(kind);

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, message);
        run.Error.ShouldStartWith($"--identity: {_documents.IdentityFile}: ", StringComparison.Ordinal);
        run.Error.ShouldNotContain(EncryptedDocuments.IdentityText, StringComparison.Ordinal);
        _documents.Sops.Files.ShouldBeEmpty();
        PrivateFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task Sudo_forgets_its_credentials_before_the_program_that_decrypts_starts()
    {
        // Arrange
        List<string> before = [];
        _documents.Decrypting = () => before.Add(_host.Harness.Commands.LastOrDefault() ?? "no program");

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldSucceedQuietly();
        before.ShouldBe(["/usr/bin/sudo -k", "/usr/bin/sudo -k"]);
    }

    [LinuxFact]
    public async Task Credentials_that_stay_cached_stop_the_run_before_the_program_that_decrypts()
    {
        // Arrange
        _host.Forgotten = new ProcessOutput(1, string.Empty, "broken");

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The credentials of sudo can still be cached. Run sudo -k.");
        _documents.Sops.Files.ShouldBeEmpty();
        _host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task An_elevated_process_refuses_the_documents_and_never_decrypts(string mode)
    {
        // Arrange
        _host.Harness.IsElevated = true;
        string[] identity = mode == "apply" ? _documents.Identity : [];

        // Act
        var run = await _host.Harness.Run(["converge", mode, Device, Desk, .. identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "private-files: The section reads a private document and writes files of your account. Run it without administrator rights.");
        Outcomes(run)[..3].ShouldBe(["private-files: blocked", "ssh-client: blocked", "authorized-keys: blocked"]);
        _documents.Sops.Files.ShouldBeEmpty();
        PrivateFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task Private_files_that_cannot_be_delivered_hold_back_home_files_only_when_an_installed_host_would_go()
    {
        // Arrange
        const string Installed = """{"domains":["forge.example.test"]}""";
        var sections = EncryptedDocuments.Sections.Replace(
            "\"files\": [", "\"files\": [{ \"target\": \"new/taken\", \"format\": \"raw\", \"member\": \"token\" }, ", StringComparison.Ordinal);
        _host.Harness.Configure(sections, EncryptedDocuments.Declaration, AgentHomeFiles);
        _host.Harness.Write("agent.json", AgentSource);
        _ = Directory.CreateDirectory(Path.Join(_host.Harness.Root, "new/taken"));

        // Act
        var fresh = await _host.Apply([Device, Desk, .. _documents.Identity]);
        _host.Harness.Write("new/agent.json", Installed);
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        Outcomes(fresh).ShouldBe(["private-files: blocked", "ssh-client: applied", "authorized-keys: applied", "home-files: applied"]);
        run.ShouldFail(ToolExitCodes.NoResult, "home-files: new/agent.json: The list domains would lose \"forge.example.test\", because nothing decides the entry of $host for new/token");
        Outcomes(run).ShouldContain("private-files: blocked");
        Outcomes(run).ShouldContain("home-files: blocked");
        var content = await File.ReadAllTextAsync(Path.Join(_host.Harness.Root, "new/agent.json"), TestContext.Current.CancellationToken);
        content.ShouldBe(Installed);
    }

    [LinuxFact]
    public async Task An_apply_delivers_the_host_that_its_plan_could_not_decide()
    {
        // Arrange
        _documents.HostsText = _documents.HostsText.Replace(EncryptedDocuments.Secret, "forge.example.test", StringComparison.Ordinal);
        _host.Harness.Configure(EncryptedDocuments.Sections, EncryptedDocuments.Declaration, AgentHomeFiles);
        _host.Harness.Write("agent.json", AgentSource);
        _host.Harness.Write("new/agent.json", """{"domains":["forge.example.test"]}""");

        // Act
        var plan = await _host.Plan(Device, Desk);
        var apply = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        plan.ShouldFail(ToolExitCodes.NoResult, "home-files: new/agent.json: The list domains would lose \"forge.example.test\", because nothing decides the entry of $host for new/token");
        apply.ExitCode.ShouldBe(ToolExitCodes.Success, apply.Error);
        var content = await File.ReadAllTextAsync(Path.Join(_host.Harness.Root, "new/agent.json"), TestContext.Current.CancellationToken);
        content.ShouldContain("forge.example.test", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Another_member_of_the_same_file_is_another_delivery()
    {
        // Arrange
        _documents.HostsText = _documents.HostsText.Replace("\"applications\"", "\"others\": { \"token\": \"other\" }, \"applications\"", StringComparison.Ordinal);
        var apply = await _host.Apply([Device, Desk, .. _documents.Identity]);
        _host.Harness.Configure(EncryptedDocuments.Sections, EncryptedDocuments.Declaration.Replace("applications", "others", StringComparison.Ordinal));

        // Act
        var plan = await _host.Plan(Device, Desk);

        // Assert
        apply.ShouldSucceedQuietly();
        Outcomes(plan)[0].ShouldBe("private-files: not compared, needs the document");
    }

    [LinuxTheory]
    [InlineData("darwin.sshHosts")]
    [InlineData("machines.darwin.sshHosts")]
    public async Task A_member_with_dots_selects_a_nested_member(string member)
    {
        // Arrange
        _documents.NestHosts(member);
        _host.Harness.Configure(EncryptedDocuments.Sections, EncryptedDocuments.Declaration.Replace("\"sshHosts\"", $"\"{member}\"", StringComparison.Ordinal));

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldSucceedQuietly();
        Outcomes(run).ShouldContain("ssh-client: applied");
        var pins = await File.ReadAllTextAsync(Path.Join(_host.Harness.Root, ".ssh/example_hosts"), TestContext.Current.CancellationToken);
        pins.ShouldContain("example ssh-ed25519", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("applications.sshHosts")]
    [InlineData("applications.token.sshHosts")]
    [InlineData("others.sshHosts")]
    [InlineData("dotted.sshHosts")]
    public async Task A_nested_member_that_is_missing_names_the_declared_path_and_no_content(string member)
    {
        // Arrange
        _documents.HostsText = _documents.HostsText.Replace("\"applications\"", "\"dotted.sshHosts\": {}, \"applications\"", StringComparison.Ordinal);
        _host.Harness.Configure(EncryptedDocuments.Sections, EncryptedDocuments.Declaration.Replace("\"sshHosts\"", $"\"{member}\"", StringComparison.Ordinal));

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldBe($"hosts/example.sops.json: The decrypted document has no member {member}.\n");
        PrivateFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task The_errors_of_the_program_that_decrypts_are_one_short_escaped_line()
    {
        // Arrange
        _host.Harness.WriteScript("sops", $"printf 'bad\\033[31m\\tkey {new string('x', 500)}\\nsecond line\\n' >&2; exit 1");
        ExecutableMap programs = new([KeyValuePair.Create("sops", Path.Join(_host.Harness.Root, "sops"))]);
        _host.Harness.FindSops = () => ProcessSopsTool.Find(new SystemToolRunner(), programs);

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "hosts/example.sops.json: sops exited with code 1: bad?[31m?key xxx");
        var line = run.Error.TrimEnd('\n');
        line.Any(char.IsControl).ShouldBeFalse(run.Error);
        line.Length.ShouldBeLessThan(300);
    }

    [LinuxFact]
    public async Task A_link_to_the_root_is_resolved_once_for_the_whole_run()
    {
        // Arrange
        using TemporaryDirectory other = new();
        var link = Path.Join(other.Path, "link");
        _ = Directory.CreateSymbolicLink(link, _host.Harness.Root);
        _host.Forgetting = () =>
        {
            Directory.Delete(link);
            _ = Directory.CreateSymbolicLink(link, other.Path);
            _host.Forgetting = static () => { };
        };

        // Act
        var run = await _host.Apply([Device, Desk, "--root", link, .. _documents.Identity]);

        // Assert
        run.ShouldSucceedQuietly("The link led to another directory after the settings were read.");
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

    [LinuxFact]
    public async Task A_document_that_becomes_writable_for_others_during_the_decryption_is_refused_for_that_reason()
    {
        // Arrange
        var file = Path.Join(_host.Harness.Root, EncryptedDocuments.Hosts);
        _documents.Decrypting = () => File.SetUnixFileMode(file, File.GetUnixFileMode(file) | UnixFileMode.OtherWrite);

        // Act
        var run = await _host.Apply([Device, Desk, .. _documents.Identity]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"so {EncryptedDocuments.Hosts} must belong to the running account or root");
        run.Error.ShouldStartWith("The check after the decryption failed: ", StringComparison.Ordinal);
        PrivateFile.ShouldNotExistAsFile();
    }
}
