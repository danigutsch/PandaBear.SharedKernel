using System.ComponentModel;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests how a program gets a decrypted value.</summary>
[Trait(TestTraitNames.CapabilityName, "SecretRun")]
public sealed class RunTests : IDisposable
{
    private readonly RepositoryScenario _scenario = new();

    [Fact]
    public async Task The_program_gets_the_value_and_listed_variables_only()
    {
        // Arrange
        var absolute = _scenario.Files.Root;
        var relative = $"relative{Path.PathSeparator}{absolute}";

        // Act
        var exitCode = await _scenario.Run(settings => settings with
        {
            VariableNames = ["CLIENT_KEY", "OTHER_KEY"],
            PassedVariableNames = ["HTTPS_PROXY", "ABSENT"],
            HostEnvironment = new Dictionary<string, string> { ["HOME"] = "/home/fixture", ["PATH"] = relative, ["HTTPS_PROXY"] = "proxy", ["UNLISTED"] = "PRIVATE" },
        });

        // Assert
        exitCode.ShouldBe(7);
        _scenario.Error.ShouldBe(string.Empty);
        var request = _scenario.Runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["--flag", "a b"]);
        request.Environment.OrderBy(static entry => entry.Key, StringComparer.Ordinal).Select(static entry => $"{entry.Key}={entry.Value}")
            .ShouldBe(["CLIENT_KEY=fixture value", "HOME=/home/fixture", "HTTPS_PROXY=proxy", "OTHER_KEY=fixture value", $"PATH={absolute}"]);
    }

    [Fact]
    public async Task The_value_comes_from_the_checked_bytes()
    {
        // Act
        _ = await _scenario.Run();

        // Assert
        var (reference, document) = _scenario.Sops.Values.ShouldHaveSingleItem();
        reference.ShouldBe("document.sops.json#db.password");
        document.ShouldBe(SopsSamples.Json([TestRecipients.First, TestRecipients.Second]));
    }

    [Fact]
    public async Task A_file_with_other_recipients_is_not_decrypted()
    {
        // Arrange
        _scenario.Files.Write(VerifiedDocumentScenario.Document, SopsSamples.Json([TestRecipients.First]));

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain("missing recipient", StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("a=b")]
    [InlineData("1A")]
    [InlineData("PATH")]
    [InlineData("PASSED")]
    [InlineData("GH_TOKEN")]
    [InlineData("gitea_token")]
    [InlineData("GITLAB_TOKEN")]
    [InlineData("CI_JOB_TOKEN")]
    [InlineData("ACTIONS_RUNTIME_TOKEN")]
    [InlineData("LD_PRELOAD")]
    [InlineData("ld_library_path")]
    [InlineData("LD_AUDIT")]
    [InlineData("LD_DEBUG_OUTPUT")]
    [InlineData("GCONV_PATH")]
    [InlineData("PYTHONPATH")]
    [InlineData("PERL5LIB")]
    [InlineData("RUBYLIB")]
    [InlineData("NODE_PATH")]
    [InlineData("java_tool_options")]
    [InlineData("CORECLR_PROFILER")]
    [InlineData("DOTNET_ADDITIONAL_DEPS")]
    [InlineData("DOTNET_PROFILER_PATH_64")]
    [InlineData("DOTNET_GCName")]
    [InlineData("DYLD_INSERT_LIBRARIES")]
    [InlineData("DOTNET_STARTUP_HOOKS")]
    [InlineData("BASH_ENV")]
    [InlineData("ENV")]
    [InlineData("NODE_OPTIONS")]
    [InlineData("PYTHONSTARTUP")]
    [InlineData("PERL5OPT")]
    [InlineData("RUBYOPT")]
    [InlineData("SOPS_AGE_KEY")]
    public async Task A_variable_that_cannot_hold_the_value_is_refused(string name)
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with { VariableNames = [name], PassedVariableNames = ["PASSED"] });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Runner.Requests.ShouldBeEmpty();
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_run_without_a_variable_is_refused()
    {
        // Act
        var exitCode = await _scenario.Run(static settings => settings with { VariableNames = [] });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain("at least one variable", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new byte[0], "The decrypted value must be text of 1 byte to 64 KiB without null characters.")]
    [InlineData(new byte[] { 0x61, 0x00 }, "The decrypted value must be text of 1 byte to 64 KiB without null characters.")]
    [InlineData(new byte[] { 0xFF }, "The decrypted value is not UTF-8 text.")]
    public async Task A_value_that_is_not_text_is_refused(byte[] value, string expected)
    {
        // Arrange
        _scenario.Sops.Value = value;

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.Trim().ShouldBe(expected);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Age_key_material_is_refused_without_showing_it()
    {
        // Arrange
        _scenario.Sops.Value = "AGE-SECRET-KEY-1FIXTURE"u8.ToArray();

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldNotContain("FIXTURE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AGE-SECRET-KEY-1X", "proxy")]
    [InlineData("--flag", "AGE-SECRET-KEY-1X")]
    public async Task Age_key_material_beside_the_value_is_refused_before_the_decryption(string argument, string passed)
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with
        {
            Arguments = [argument],
            PassedVariableNames = ["HTTPS_PROXY"],
            HostEnvironment = new Dictionary<string, string> { ["HTTPS_PROXY"] = passed },
        });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Sops.Values.ShouldBeEmpty();
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("client", "secrets/service.sops.json#db.password", "absolute path")]
    [InlineData("", "secrets/service.sops.json#db.password", "absolute path")]
    [InlineData(null, "secrets/service.sops.json", "")]
    [InlineData(null, "secrets/missing.sops.json#db.password", "does not exist")]
    public async Task An_invalid_request_starts_nothing(string? program, string secret, string expected)
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with { Program = program ?? settings.Program, Secret = secret });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldNotBe(string.Empty);
        _scenario.Error.ShouldContain(expected, StringComparison.Ordinal);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_of_sops_starts_nothing()
    {
        // Arrange
        _scenario.Sops.IsFailing = true;

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("LD_PRELOAD")]
    [InlineData("SOPS_AGE_KEY_FILE")]
    [InlineData("ACTIONS_ID_TOKEN_REQUEST_TOKEN")]
    public async Task A_host_variable_that_the_program_must_not_receive_is_refused(string name)
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with { PassedVariableNames = [name] });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain(name, StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(64 * 1024, 7)]
    [InlineData((64 * 1024) + 1, 125)]
    public async Task A_value_has_at_most_64_kibibytes(int length, int expected)
    {
        // Arrange
        _scenario.Sops.Value = Encoding.ASCII.GetBytes(new string('a', length));

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_value_with_line_ends_arrives_unchanged()
    {
        // Arrange
        _scenario.Sops.Value = "first\r\nsecond\n"u8.ToArray();

        // Act
        _ = await _scenario.Run();

        // Assert
        _scenario.Runner.Requests.ShouldHaveSingleItem().Environment["CLIENT_KEY"].ShouldBe("first\r\nsecond\n");
    }

    [Fact]
    public async Task The_decrypted_bytes_are_gone_when_the_program_starts()
    {
        // Arrange
        var isDisposed = false;
        _scenario.Runner.Started = () => isDisposed = _scenario.Sops.Returned.ShouldHaveSingleItem().IsDisposed;

        // Act
        _ = await _scenario.Run();

        // Assert
        isDisposed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    public async Task A_search_path_without_an_absolute_directory_is_left_out(string path)
    {
        // Act
        _ = await _scenario.Run(settings => settings with { HostEnvironment = new Dictionary<string, string> { ["PATH"] = path } });

        // Assert
        _scenario.Runner.Requests.ShouldHaveSingleItem().Environment.Keys.ShouldNotContain("PATH");
    }

    [Fact]
    public async Task Rules_of_another_root_decide()
    {
        // Arrange
        using var trusted = VerifiedDocumentScenario.WithAddedRecipient();

        // Act
        var exitCode = await _scenario.Run(settings => settings with { RulesRoot = trusted.Root });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain(TestRecipients.Third, StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("rel")]
    public async Task A_rules_root_that_is_not_absolute_is_refused(string rulesRoot)
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with { RulesRoot = rulesRoot });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain("absolute path", StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_program_path_with_parent_components_is_refused()
    {
        // Arrange
        var name = Path.GetFileName(Path.GetDirectoryName(_scenario.Program)!);

        // Act
        var exitCode = await _scenario.Run(settings => settings with { Program = Path.Join(Path.GetDirectoryName(settings.Program), "..", name, "client") });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain("'..'", StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_that_becomes_changeable_during_the_decryption_is_not_started()
    {
        // Arrange
        _scenario.Sops.Decrypting = () => File.SetUnixFileMode(_scenario.Program, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Sops.Values.Count.ShouldBe(1);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_below_a_directory_that_others_can_change_is_refused(bool isLinked)
    {
        // Arrange
        var open = Directory.CreateDirectory(_scenario.Files.PathOf("open")).FullName;
        var program = Path.Combine(open, "client");
        if (isLinked)
        {
            File.CreateSymbolicLink(program, _scenario.Program);
        }
        else
        {
            File.Copy(_scenario.Program, program);
        }

        File.SetUnixFileMode(open, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);

        // Act
        var exitCode = await _scenario.Run(settings => settings with { Program = program });

        // Assert
        exitCode.ShouldBe(125);
        _scenario.Error.ShouldContain("directory above the program", StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [SymbolicLinkFact]
    public async Task A_program_behind_links_is_started_by_the_name_that_was_given()
    {
        // Arrange
        var directory = _scenario.Files.PathOf("linked");
        Directory.CreateSymbolicLink(directory, Path.GetDirectoryName(_scenario.Program)!);
        var link = _scenario.Files.PathOf("tool");
        File.CreateSymbolicLink(link, Path.Combine("linked", "client"));

        // Act
        var exitCode = await _scenario.Run(settings => settings with { Program = link });

        // Assert
        exitCode.ShouldBe(7);
        _scenario.Runner.Requests.ShouldHaveSingleItem().Executable.ShouldBe(link);
    }

    [Fact]
    public async Task A_missing_program_has_its_own_exit_code()
    {
        // Arrange
        File.Delete(_scenario.Program);

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(127);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_directory_is_not_a_program()
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with { Program = _scenario.Files.Root });

        // Assert
        exitCode.ShouldBe(126);
        _scenario.Error.ShouldContain("regular file", StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(true, 1000u, true)]
    [InlineData(false, 0u, true)]
    [InlineData(false, 1000u, false)]
    [UnsupportedOSPlatform("windows")]
    public void A_program_of_another_account_is_not_trusted(bool isOwned, uint owner, bool expected)
    {
        // Act
        var isTrusted = RunProgram.IsTrusted(isOwned, owner, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.OtherExecute);

        // Assert
        isTrusted.ShouldBe(expected);
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherWrite)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_that_others_can_change_is_refused(UnixFileMode extra)
    {
        // Arrange
        File.SetUnixFileMode(_scenario.Program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | extra);
        var link = _scenario.Files.PathOf("link");
        File.CreateSymbolicLink(link, _scenario.Program);

        // Act
        var direct = await _scenario.Run();
        var linked = await _scenario.Run(settings => settings with { Program = link });

        // Assert
        direct.ShouldBe(125);
        linked.ShouldBe(125);
        _scenario.Error.ShouldContain("others can change", StringComparison.Ordinal);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_without_the_execute_permission_is_not_started()
    {
        // Arrange
        File.SetUnixFileMode(_scenario.Program, UnixFileMode.UserRead);

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(126);
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(2, 127)]
    [InlineData(13, 126)]
    public async Task A_failed_start_tells_whether_something_was_missing(int error, int expected)
    {
        // Arrange
        _scenario.Runner.Started = () => throw new InvalidOperationException("Failed to start client.", new Win32Exception(error));

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(expected);
        _scenario.Error.ShouldContain("Failed to start", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_program_that_was_killed_has_its_own_exit_code()
    {
        // Arrange
        _scenario.Runner.Started = static () => throw new OperationCanceledException();

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(137);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
