using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests how a program gets a value that the caller reads from a stream, such as standard input.</summary>
[Trait(TestTraitNames.CapabilityName, "SecretRun")]
public sealed class RunInputTests : IDisposable
{
    private const string OutOfRange = "The value from standard input must be text of 1 byte to 64 KiB without null characters.";

    private readonly RepositoryScenario _scenario = new();

    [Fact]
    public async Task The_program_gets_the_value_in_its_variable_and_an_ended_input()
    {
        // Arrange
        using RecordedInput input = new("fixture value"u8.ToArray());

        // Act
        var exitCode = await _scenario.RunWithInput(input, static settings => settings with { Arguments = ["--flag"] });

        // Assert
        exitCode.ShouldBe(7);
        _scenario.Error.ShouldBe(string.Empty);
        _scenario.Sops.Values.ShouldBeEmpty();
        var request = _scenario.Runner.Requests.ShouldHaveSingleItem();
        request.Environment.ShouldHaveSingleItem().ShouldBe(new KeyValuePair<string, string>("CLIENT_KEY", "fixture value"));
        request.Arguments.ShouldBe(["--flag"]);
        request.HasEndedInput.ShouldBeTrue();
        request.EndsGracefully.ShouldBeTrue();
    }

    [Fact]
    public async Task A_decrypted_value_leaves_the_program_the_input_of_the_caller()
    {
        // Act
        _ = await _scenario.Run();

        // Assert
        _scenario.Runner.Requests.ShouldHaveSingleItem().HasEndedInput.ShouldBeFalse();
    }

    [Theory]
    [InlineData("value", "value")]
    [InlineData("value\n", "value")]
    [InlineData("value\r\n", "value")]
    [InlineData("value\n\n", "value\n")]
    [InlineData("value\r\n\r\n", "value\r\n")]
    [InlineData("value\r", "value\r")]
    [InlineData(" value\t\n", " value\t")]
    [InlineData("first\r\nsecond\nthird\n", "first\r\nsecond\nthird")]
    public async Task Exactly_one_line_end_after_the_value_is_removed(string content, string expected)
    {
        // Arrange
        using RecordedInput input = new(Encoding.UTF8.GetBytes(content));

        // Act
        _ = await _scenario.RunWithInput(input);

        // Assert
        _scenario.Runner.Requests.ShouldHaveSingleItem().Environment["CLIENT_KEY"].ShouldBe(expected);
    }

    [Theory]
    [InlineData(new byte[0], OutOfRange)]
    [InlineData(new byte[] { 0x0A }, OutOfRange)]
    [InlineData(new byte[] { 0x0D, 0x0A }, OutOfRange)]
    [InlineData(new byte[] { 0x61, 0x00 }, OutOfRange)]
    [InlineData(new byte[] { 0xFF }, "The value from standard input is not UTF-8 text.")]
    public async Task A_value_that_is_not_text_is_refused(byte[] content, string expected)
    {
        // Arrange
        using RecordedInput input = new(content);

        // Act
        var exitCode = await _scenario.RunWithInput(input);

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.Trim().ShouldBe(expected);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(64 * 1024, "", 7)]
    [InlineData(64 * 1024, "\n", 7)]
    [InlineData(64 * 1024, "\r\n", 7)]
    [InlineData((64 * 1024) + 1, "", 125)]
    [InlineData((64 * 1024) + 1, "\n", 125)]
    [InlineData(128 * 1024, "\r\n", 125)]
    public async Task A_value_has_at_most_64_kibibytes_without_its_line_end(int length, string lineEnd, int expected)
    {
        // Arrange
        using RecordedInput input = new(Encoding.ASCII.GetBytes(new string('a', length) + lineEnd));

        // Act
        var exitCode = await _scenario.RunWithInput(input);

        // Assert
        exitCode.ShouldBe(expected);
        _scenario.Error.Trim().ShouldBe(expected == 125 ? OutOfRange : string.Empty);
    }

    [Theory]
    [InlineData("AGE-SECRET-KEY-1FIXTURE\n")]
    [InlineData("age-plugin-FIXTURE")]
    public async Task Age_key_material_is_refused_without_showing_it(string content)
    {
        // Arrange
        using RecordedInput input = new(Encoding.UTF8.GetBytes(content));

        // Act
        var exitCode = await _scenario.RunWithInput(input);

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.Trim().ShouldBe("The program does not receive age key material, neither as an argument nor in a variable.");
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("LD_PRELOAD", null, 125)]
    [InlineData("1A", null, 125)]
    [InlineData("CLIENT_KEY", "client", 125)]
    [InlineData("CLIENT_KEY", "/missing/client", 127)]
    public async Task An_invalid_name_or_program_leaves_the_input_unread(string variable, string? program, int expected)
    {
        // Arrange
        using RecordedInput input = new("fixture value"u8.ToArray());

        // Act
        var exitCode = await _scenario.RunWithInput(input, settings => settings with { VariableNames = [variable], Program = program ?? settings.Program });

        // Assert
        exitCode.ShouldBe(expected);
        input.IsOpened.ShouldBeFalse();
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("AGE-SECRET-KEY-1X", "proxy")]
    [InlineData("--flag", "AGE-SECRET-KEY-1X")]
    public async Task Age_key_material_beside_the_value_leaves_the_input_unread(string argument, string passed)
    {
        // Arrange
        using RecordedInput input = new("fixture value"u8.ToArray());

        // Act
        var exitCode = await _scenario.RunWithInput(input, settings => settings with
        {
            Arguments = [argument],
            PassedVariableNames = ["HTTPS_PROXY"],
            HostEnvironment = new Dictionary<string, string> { ["HTTPS_PROXY"] = passed },
        });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.Trim().ShouldBe("The program does not receive age key material, neither as an argument nor in a variable.");
        input.IsOpened.ShouldBeFalse();
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("document.sops.json#db.password", null, null, "Set either the secret of an encrypted file or the stream")]
    [InlineData(null, "/keys/id.txt", null, "belong to an encrypted file")]
    [InlineData(null, null, "/srv/reviewed", "belong to an encrypted file")]
    public async Task Settings_of_an_encrypted_file_are_refused_together_with_an_input(string? secret, string? identity, string? rulesRoot, string expected)
    {
        // Arrange
        using RecordedInput input = new("fixture value"u8.ToArray());

        // Act
        var exitCode = await _scenario.RunWithInput(input, settings => settings with { Secret = secret, IdentityPath = identity, RulesRoot = rulesRoot });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain(expected, StringComparison.Ordinal);
        input.IsOpened.ShouldBeFalse();
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_run_without_a_source_of_the_value_is_refused()
    {
        // Act
        var exitCode = await _scenario.Run(static settings => settings with { Secret = null });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain("Set either the secret of an encrypted file or the stream", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_bytes_that_were_read_are_cleared_when_the_program_starts()
    {
        // Arrange
        using RecordedInput input = new("fixture value\n"u8.ToArray());
        var isCleared = false;
        _scenario.Runner.Started = () => isCleared = input.IsCleared;

        // Act
        _ = await _scenario.RunWithInput(input);

        // Assert
        isCleared.ShouldBeTrue();
    }

    [Fact]
    public async Task The_bytes_of_a_refused_value_are_cleared()
    {
        // Arrange
        using RecordedInput input = new([0x61, 0xFF]);

        // Act
        var exitCode = await _scenario.RunWithInput(input);

        // Assert
        exitCode.ShouldBe(125);
        input.IsCleared.ShouldBeTrue();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_that_becomes_changeable_while_the_input_is_read_is_not_started()
    {
        // Arrange
        using RecordedInput input = new("fixture value"u8.ToArray());
        input.Reading = () => File.SetUnixFileMode(_scenario.Program, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);

        // Act
        var exitCode = await _scenario.RunWithInput(input);

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cancellation_does_not_wait_for_an_input_that_never_ends()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using ManualResetEventSlim release = new();
        TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using RecordedInput input = new("fixture value"u8.ToArray());
        input.Reading = () =>
        {
            reading.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
        };
        var run = Task.Run(async () => await _scenario.RunWithInput(input, cancellationToken: cancellation.Token), TestContext.Current.CancellationToken);
        await reading.Task;

        // Act
        await cancellation.CancelAsync();
        Func<Task> act = async () => _ = await run.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrowAssignableTo<OperationCanceledException>();
        release.Set();
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
