using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tool.Tests.Component.AuthorizedKeysMatchScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests how <c>authorized-keys match</c> compares the keys on standard input with the declared document.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class AuthorizedKeysMatchCommandTests
{
    [LinuxFact]
    public async Task The_declared_key_with_another_comment_matches_and_changes_nothing()
    {
        // Arrange
        using var device = WithDocuments();

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe("authorized-keys: the keys on standard input are the declared keys of example-desk\n");
        device.Harness.Commands.ShouldBeEmpty();
        device.Documents.Sops.Files.Count.ShouldBe(1);
        device.Documents.Decrypted.ShouldAllSatisfy(static decrypted => decrypted.IsDisposed.ShouldBeTrue());
        Path.Join(device.Harness.Root, ".ssh").ShouldNotExistAsDirectory();
    }

    [LinuxFact]
    public async Task A_vault_item_is_compared_without_an_identity_file()
    {
        // Arrange
        using var device = WithVault(isLocked: false);

        // Act
        var run = await device.MatchWithoutIdentity();

        // Assert
        run.ShouldSucceedQuietly();
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_locked_vault_has_its_own_exit_code()
    {
        // Arrange
        using var device = WithVault(isLocked: true);

        // Act
        var run = await device.MatchWithoutIdentity();

        // Assert
        run.ShouldFail(3, "The vault is locked");
    }

    [LinuxFact]
    public async Task An_encrypted_file_needs_an_identity_file()
    {
        // Arrange
        using var device = WithDocuments();

        // Act
        var run = await device.MatchWithoutIdentity();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Name the age identity file with --identity.");
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Other_keys_exit_1_and_are_not_shown()
    {
        // Arrange
        using var device = WithDocuments();
        device.Offer(Declared, Other);

        // Act
        var run = await device.Match();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldBe("authorized-keys: the keys on standard input differ from the declared keys of example-desk\n");
        run.Error.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("from=\\\"192.0.2.1\\\" ")]
    [InlineData("command=\\\"/bin/true\\\" ")]
    public async Task The_declared_key_with_login_options_is_refused(string options)
    {
        // Arrange
        using var device = WithDocuments();
        device.Offer(options + Declared);

        // Act
        var run = await device.Match();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldBe("Standard input: The member sshKeys[0] must be a public key on one line without login options.\n");
        run.Output.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("missing", "Standard input: The document has no member missing.\n")]
    [InlineData("other", "Standard input: The member other must be a public key on one line without login options.\n")]
    public async Task A_member_without_keys_is_refused_without_a_quote(string member, string message)
    {
        // Arrange
        using var device = WithDocuments();

        // Act
        var run = await device.Match(member: member);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldBe(message);
        run.Output.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("""{ "sshKeys": [], "sshKeys": [] }""")]
    [InlineData("""{ "private-comment": """)]
    [InlineData("")]
    public async Task Input_that_is_no_object_with_distinct_names_is_refused_without_a_quote(string input)
    {
        // Arrange
        using var device = WithDocuments();
        device.Harness.Input = input;

        // Act
        var run = await device.Match();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldBe("Standard input: The document is not a JSON object with distinct member names.\n");
    }

    [LinuxFact]
    public async Task A_terminal_is_refused_before_the_program_that_decrypts()
    {
        // Arrange
        using var device = WithDocuments();
        device.Harness.Input = null;

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command reads a JSON document from standard input. Pipe it to the command.");
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(0, ToolExitCodes.Success)]
    [InlineData(1, ToolExitCodes.NoResult)]
    public async Task Standard_input_over_the_limit_is_refused(int excess, int exitCode)
    {
        // Arrange
        using var device = WithDocuments();
        device.Harness.Input = device.Harness.Input!.PadRight((1024 * 1024) + excess);

        // Act
        var run = await device.Match();

        // Assert
        run.ExitCode.ShouldBe(exitCode, run.Error);
        run.Error.ShouldBe(excess == 0 ? string.Empty : "Standard input is larger than 1 MiB.\n");
    }

    [LinuxTheory]
    [InlineData("sshKeys", 0)]
    [InlineData("missing", 0)]
    [InlineData("sshKeys", 1024 * 1024)]
    public async Task The_buffers_of_standard_input_are_overwritten(string member, int length)
    {
        // Arrange
        using var device = WithDocuments();
        device.Harness.Input = device.Harness.Input!.PadRight(length + 1);
        using var input = device.KeepBuffers();

        // Act
        _ = await device.Match(member: member);

        // Assert
        input.Filled.ShouldNotBeEmpty();
        input.Filled.ShouldAllSatisfy(static buffer => buffer.Span.IndexOfAnyExcept((byte)0).ShouldBe(-1));
    }

    [LinuxFact]
    public async Task Input_that_arrives_after_the_limit_is_overwritten_too()
    {
        // Arrange
        using var device = WithDocuments();
        using var input = device.KeepBuffers();
        TaskCompletionSource arrival = new(TaskCreationOptions.RunContinuationsAsynchronously);
        input.Reading = () => arrival.Task;
        device.Harness.InputLimit = TimeSpan.FromMilliseconds(10);

        // Act
        var run = await device.Match();
        arrival.SetResult();
        var isOverwritten = SpinWait.SpinUntil(
            () => input.Filled is [var buffer, ..] && buffer.Span.IndexOfAnyExcept((byte)0) < 0, TimeSpan.FromSeconds(30));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Standard input did not end within 0.01 seconds.");
        isOverwritten.ShouldBeTrue();
    }

    [LinuxFact]
    public async Task A_read_that_was_left_behind_stops_at_the_next_part_and_overwrites_it()
    {
        // Arrange
        using var device = WithDocuments();
        using var input = device.KeepBuffers();
        using CancellationTokenSource cancellation = new();
        TaskCompletionSource arrival = new(TaskCreationOptions.RunContinuationsAsynchronously);
        input.ChunkSize = 16;
        input.Reading = async () =>
        {
            if (input.Filled.Count > 0)
            {
                // WHY: The end of the run continues on the thread that cancels, so this read must not wait for it.
                cancellation.CancelAfter(TimeSpan.Zero);
                await arrival.Task;
            }
        };

        // Act
        var exception = await Record.ExceptionAsync(async () => await device.Match(cancellation.Token));
        arrival.SetResult();
        var isOverwritten = SpinWait.SpinUntil(
            () => input.Filled is [_, var last] && last.Span.IndexOfAnyExcept((byte)0) < 0, TimeSpan.FromSeconds(5));

        // Assert
        var wasCanceled = exception is OperationCanceledException;
        wasCanceled.ShouldBeTrue();
        isOverwritten.ShouldBeTrue();
        input.Filled.Count.ShouldBe(2);
    }

    [LinuxFact]
    public async Task A_document_for_another_device_is_refused()
    {
        // Arrange
        using var device = WithDocuments();

        // Act
        var run = await device.Match("example-lap");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The document of authorizedKeys is for another device than --device names.");
        run.Output.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_file_with_other_recipients_is_not_decrypted()
    {
        // Arrange
        using var device = WithDocuments();
        device.Documents.WriteForOtherRecipients(EncryptedDocuments.Keys);

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The file does not carry exactly the recipients of its creation rule");
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_encrypted_files_can_have_their_own_root()
    {
        // Arrange
        using var device = WithDocumentsBelow("secrets");

        // Act
        var other = await device.MatchBelow("secrets");
        var repository = await device.Match();

        // Assert
        other.ShouldSucceedQuietly();
        repository.ShouldFail(ToolExitCodes.NoResult, "sharedkernel-secrets.json");
        device.Documents.Sops.Files.Count.ShouldBe(1);
    }

    [LinuxFact]
    public async Task The_recipient_rules_of_the_other_root_apply()
    {
        // Arrange
        using var device = WithDocuments();
        EncryptedDocuments other = new(device.Harness, "secrets");
        other.WriteForOtherRecipients(EncryptedDocuments.Keys);

        // Act
        var run = await device.MatchBelow("secrets");
        other.AllowOnlyFirstRecipient();
        var allowed = await device.MatchBelow("secrets");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The file does not carry exactly the recipients of its creation rule");
        allowed.ShouldSucceedQuietly("The rules of the root of the repository do not allow this file.");
        other.Sops.Files.Count.ShouldBe(1);
    }

    [LinuxFact]
    public async Task Another_root_that_does_not_exist_is_refused()
    {
        // Arrange
        using var device = WithDocuments();

        // Act
        var run = await device.MatchBelow("missing");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult, run.Output);
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_shared_identity_file_is_refused_before_the_program_that_decrypts()
    {
        // Arrange
        using var device = WithDocuments();
        device.Documents.BreakIdentity("shared");

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "lets others use it");
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_declared_document_that_is_not_valid_is_named_and_not_quoted()
    {
        // Arrange
        using var device = WithDocuments();
        device.Documents.KeysText = """{ "version": 1, "device": "example-desk", "authorizedKeys": ["private-comment"] }""";

        // Act
        var run = await device.Match();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldBe("The document of authorizedKeys is not valid: authorizedKeys[0] must be a distinct ed25519 public key without login options.\n");
    }

    [LinuxFact]
    public async Task A_configuration_without_the_document_is_refused()
    {
        // Arrange
        using AuthorizedKeysMatchScenario device = new();

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "has no documents.authorizedKeys section, which this command needs.");
    }

    [LinuxFact]
    public async Task An_elevated_process_never_decrypts()
    {
        // Arrange
        using var device = WithDocuments();
        device.Harness.IsElevated = true;

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The command reads a private document. Run it without administrator rights.");
        device.Documents.Sops.Files.ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_operating_system_is_refused()
    {
        // Arrange
        using var device = WithDocuments();
        device.Harness.IsMacOS = true;

        // Act
        var run = await device.Match();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command needs Linux.");
    }
}
