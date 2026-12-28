using System.IO.Pipelines;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests that <c>private-files</c> takes a document only from standard input, and never prints a value of it.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class PrivateFilesCommandTests
{
    private const string Section = """ "privateFiles": { "receipt": "receipt", "files": [{ "target": "new/token", "format": "raw", "member": "service.token" }] } """;
    private const string Document = """{ "service": { "token": "synthetic-secret" } }""";

    [LinuxTheory]
    [InlineData("plan", ".config/sharedkernel-workstation.json")]
    [InlineData("apply", ".config/sharedkernel-workstation.json")]
    [InlineData("status", ".config/sharedkernel-workstation.json")]
    [InlineData("apply", ".config")]
    [InlineData("apply", "")]
    [SupportedOSPlatform("linux")]
    public async Task A_configuration_that_another_account_can_change_never_gets_a_secret(string command, string path)
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document };
        File.SetUnixFileMode(Path.Join(harness.Root, path), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);

        // Act
        var run = await harness.Run("private-files", command, "--revision", "one");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("decides which programs run, what an elevated command does, or where a secret goes", StringComparison.Ordinal);
        File.Exists(Path.Join(harness.Root, "new/token")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_status_on_a_windows_host_names_the_missing_check()
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document, IsWindows = true };
        _ = await harness.Run("private-files", "apply", "--revision", "one");

        // Act
        var run = await harness.Run("private-files", "status", "--revision", "one");

        // Assert
        (run.ExitCode, run.Output).ShouldBe((ToolExitCodes.Success, "private-files: delivered\n"));
        run.Error.ShouldBe("private-files: note: the access control lists of the files were not checked. plan checks them.\n");
    }

    [LinuxFact]
    public async Task A_delivery_is_planned_applied_and_known_afterwards()
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document };

        // Act
        var before = await harness.Run("private-files", "status", "--revision", "one");
        var plan = await harness.Run("private-files", "plan", "--revision", "one");
        var apply = await harness.Run("private-files", "apply", "--revision", "one");
        harness.Input = null;
        var after = await harness.Run("private-files", "status", "--revision", "one");
        var other = await harness.Run("private-files", "status", "--revision", "two");

        // Assert
        (before.ExitCode, before.Output).ShouldBe((ToolExitCodes.Failed, "private-files: not delivered\n"));
        (plan.ExitCode, plan.Output).ShouldBe((ToolExitCodes.Failed, "private-files: would create new/token\nprivate-files: would record the delivery in receipt\n"));
        apply.ShouldSucceed();
        apply.Output.ShouldBe("private-files: create new/token\nprivate-files: record the delivery in receipt\n");
        var content = await File.ReadAllTextAsync(Path.Join(harness.Root, "new/token"), TestContext.Current.CancellationToken);
        content.ShouldBe("synthetic-secret");
        (after.ExitCode, after.Output).ShouldBe((ToolExitCodes.Success, "private-files: delivered\n"));
        other.ExitCode.ShouldBe(ToolExitCodes.Failed);
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_host_that_is_neither_linux_nor_windows_gets_its_files()
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document, IsMacOS = true };

        // Act
        var apply = await harness.Run("private-files", "apply", "--revision", "one");
        var status = await harness.Run("private-files", "status", "--revision", "one");

        // Assert
        apply.ShouldSucceed();
        var content = await File.ReadAllTextAsync(Path.Join(harness.Root, "new/token"), TestContext.Current.CancellationToken);
        content.ShouldBe("synthetic-secret");
        (status.ExitCode, status.Output, status.Error).ShouldBe((ToolExitCodes.Success, "private-files: delivered\n", string.Empty));
    }

    [LinuxTheory]
    [InlineData("{ \"synthetic-secret\"", "The decrypted document is not a JSON object with distinct member names.")]
    [InlineData("""{ "service": { "token": ["synthetic-secret"] } }""", "private-files: new/token: The member service.token of the decrypted document must be a text that is not empty.")]
    public async Task A_document_that_is_not_usable_exits_2_without_a_quote(string document, string expected)
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = document };

        // Act
        var run = await harness.Run("private-files", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
    }

    [LinuxFact]
    public async Task A_terminal_as_standard_input_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Section);

        // Act
        var run = await harness.Run("private-files", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command reads a JSON document from standard input. Pipe it to the command.");
    }

    [LinuxFact]
    public async Task A_pipe_that_never_closes_exits_2_after_the_limit()
    {
        // Arrange
        Pipe pipe = new();
        await using var input = pipe.Reader.AsStream();
        using WorkstationHarness harness = new(Section) { InputStream = input, InputLimit = TimeSpan.FromMilliseconds(10) };

        // Act
        var run = await harness.Run("private-files", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Standard input did not end within 0.01 seconds.");
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("status")]
    public async Task A_revision_that_is_no_plain_word_exits_2(string command)
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document };

        // Act
        var run = await harness.Run("private-files", command, "--revision", "a b");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldStartWith("The revision must have 1 to 128 letters", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_missing_section_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { Input = Document };

        // Act
        var run = await harness.Run("private-files", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json has no privateFiles section, which this command needs.");
    }
}
