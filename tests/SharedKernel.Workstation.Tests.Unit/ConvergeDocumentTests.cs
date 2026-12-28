using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that <see cref="WorkstationConverge"/> takes every document before it changes anything, and leaves none behind.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeDocumentTests
{
    private static readonly string[] DocumentSteps = ["private-files", "ssh-client", "authorized-keys"];
    private readonly FakeDocuments _documents = new();

    [LinuxFact]
    public async Task A_plan_compares_no_section_that_needs_a_document()
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, SshClient, AuthorizedKeys);

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["private-files: Changes", "ssh-client: Changes", "authorized-keys: Changes"]);
        report.NotCompared.ShouldBe(DocumentSteps);
        report.Notes.ShouldBeEmpty();
        _documents.Contents.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_apply_delivers_every_document_and_ends_clean()
    {
        // Arrange
        using var host = _documents.Host(AuthorizedKeys, SshClient, PrivateFiles);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["private-files: Applied", "ssh-client: Applied", "authorized-keys: Applied"]);
        report.Verification.ShouldNotBeNull().IsComplete.ShouldBeTrue();
        report.NotCompared.ShouldBeEmpty();
        var delivered = await File.ReadAllTextAsync(host.PrivateFile, TestContext.Current.CancellationToken);
        delivered.ShouldBe(Secret);
        _documents.Reads.Count.ShouldBe(1);
    }

    [LinuxTheory]
    [InlineData("0123abcd", ObservationKind.Satisfied)]
    [InlineData("4567abcd", ObservationKind.Changes)]
    public async Task A_plan_knows_the_delivered_revision_of_private_files(string revision, ObservationKind expected)
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles);
        _ = await host.Apply();
        _documents.Revision = revision;

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.ShouldHaveSingleItem().Observed.Kind.ShouldBe(expected);
        report.NotCompared.ShouldBe(expected == ObservationKind.Satisfied ? [] : ["private-files"]);
    }

    [LinuxTheory]
    [InlineData($$"""{ "version": 1, "hosts": "{{Secret}}" }""")]
    [InlineData($"{{ \"{Secret}\"")]
    [InlineData($$"""{ "version": 1, "hosts": [{ "alias": "{{Secret}} x", "ed25519HostKeys": [] }] }""")]
    public async Task A_document_that_is_not_valid_changes_nothing_and_is_not_quoted(string document)
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, SshClient, HomeFiles);
        _documents.SshClient = document;

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().ToString().ShouldNotContain(Secret, StringComparison.Ordinal);
        host.PrivateFile.ShouldNotExistAsFile();
        host.HomeFile.ShouldNotExistAsFile();
        _documents.Contents.ShouldAllSatisfy(static content => content.ShouldAllSatisfy(static value => value.ShouldBe((byte)0)));
    }

    [LinuxTheory]
    [InlineData("{}", "The decrypted document has no member token.")]
    [InlineData("""{ "token": null }""", "The member token of the decrypted document is null.")]
    [InlineData("""{ "token": 5 }""", "The member token of the decrypted document must be a text that is not empty.")]
    public async Task A_document_without_a_usable_value_changes_nothing(string document, string problem)
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, SshClient, HomeFiles);
        _documents.PrivateFiles = document;

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe($"The document of privateFiles is not valid: new/token: {problem}");
        Path.Join(host.Root, ".ssh/config").ShouldNotExistAsFile();
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task Authorized_keys_of_another_device_are_refused_and_change_nothing()
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, AuthorizedKeys);
        host.Device = "example-lap";

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe("The document of authorizedKeys is for another device than --device names.");
        host.PrivateFile.ShouldNotExistAsFile();
        host.KeyFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Authorized_keys_without_a_device_stop_the_run_before_a_document_is_read(bool apply)
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, AuthorizedKeys);
        host.Device = null;

        // Act
        var exception = await Record.ExceptionAsync(async () => await host.Run(apply, TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe("The document of authorizedKeys is for one device. Name this one with --device.");
        _documents.Reads.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_apply_without_a_decrypted_document_is_refused()
    {
        // Arrange
        using var host = _documents.Host(HomeFiles, SshClient);
        _documents.IsLocked = true;

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe("The document of sshClient was not decrypted.");
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData("success")]
    [InlineData("failure")]
    [InlineData("cancellation")]
    [InlineData("exception")]
    public async Task Decrypted_bytes_are_zeroed_before_a_section_without_a_document_runs(string end)
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using var host = _documents.Host(PrivateFiles, SshClient, AuthorizedKeys, Dconf);
        List<bool> cleared = [];
        host.Fails = _ => end == "failure";
        host.Running = _ =>
        {
            // WHY: sudo -k runs before the documents are read.
            if (!_documents.Contents.Any())
            {
                return;
            }

            cleared.Add(_documents.Contents.All(static content => content.All(static value => value == 0)));
            if (end == "exception")
            {
                throw new FormatException(end);
            }
        };
        host.Changing = _ =>
        {
            if (end == "cancellation")
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }
        };

        // Act
        var exception = await Record.ExceptionAsync(async () => await host.Run(apply: true, cancellation.Token));

        // Assert
        var type = exception?.GetType();
        type.ShouldBe(end switch { "exception" => typeof(FormatException), "cancellation" => typeof(OperationCanceledException), _ => null });
        cleared.ShouldNotBeEmpty();
        cleared.ShouldNotContain(false, userMessage: "The steps need no bytes once their document is parsed.");
        _documents.Contents.Count().ShouldBe(3);
        _documents.Contents.ShouldAllSatisfy(static content => content.ShouldAllSatisfy(static value => value.ShouldBe((byte)0)));
    }

    [LinuxFact]
    public async Task Only_the_documents_of_declared_sections_of_this_system_are_read()
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, AuthorizedKeys);
        host.IsWindows = true;

        // Act
        var report = await host.Plan();

        // Assert
        _documents.Reads.ShouldHaveSingleItem().ShouldBe(["privateFiles"]);
        report.Notes.ShouldBe(["authorized-keys: not run by converge, because it needs Linux"]);
    }

    [LinuxFact]
    public async Task A_host_that_is_neither_linux_nor_windows_gets_its_private_files()
    {
        // Arrange
        using var host = _documents.Host(PrivateFiles, AuthorizedKeys);
        host.IsMacOS = true;

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["private-files: Applied"]);
        report.Notes.ShouldBe(["authorized-keys: not run by converge, because it needs Linux"]);
        var delivered = await File.ReadAllTextAsync(host.PrivateFile, TestContext.Current.CancellationToken);
        delivered.ShouldBe(Secret);
    }

    [LinuxFact]
    public async Task A_run_without_a_section_that_needs_a_document_reads_none()
    {
        // Arrange
        using var host = _documents.Host(HomeFiles);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["home-files: Applied"]);
        _documents.Reads.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_section_without_a_declared_document_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(PrivateFiles, SshClient, """ "documents": { "privateFiles": { "file": "hosts/example.sops.json" } } """);
        host.ReadDocuments = _documents.Read;

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["private-files: Changes"]);
        report.Notes.ShouldBe(["ssh-client: not run by converge, because it needs a decrypted document"]);
    }
}
