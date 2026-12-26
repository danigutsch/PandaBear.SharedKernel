using SharedKernel.Processes;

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
        exitCode.ShouldBe(ToolExitCodes.NoResult);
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
    public async Task A_variable_that_cannot_hold_the_value_is_refused(string name)
    {
        // Act
        var exitCode = await _scenario.Run(settings => settings with { VariableNames = [name], PassedVariableNames = ["PASSED"] });

        // Assert
        exitCode.ShouldBe(ToolExitCodes.NoResult);
        _scenario.Runner.Requests.ShouldBeEmpty();
        _scenario.Sops.Values.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_run_without_a_variable_is_refused()
    {
        // Act
        var exitCode = await _scenario.Run(static settings => settings with { VariableNames = [] });

        // Assert
        exitCode.ShouldBe(ToolExitCodes.NoResult);
        _scenario.Error.ShouldContain("at least one variable", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x61, 0x00 })]
    [InlineData(new byte[] { 0xFF })]
    public async Task A_value_that_is_not_text_is_refused(byte[] value)
    {
        // Arrange
        _scenario.Sops.Value = value;

        // Act
        var exitCode = await _scenario.Run();

        // Assert
        exitCode.ShouldBe(ToolExitCodes.NoResult);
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
        exitCode.ShouldBe(ToolExitCodes.NoResult);
        _scenario.Error.ShouldNotContain("FIXTURE", StringComparison.Ordinal);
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
        exitCode.ShouldBe(ToolExitCodes.NoResult);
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
        exitCode.ShouldBe(ToolExitCodes.NoResult);
        _scenario.Runner.Requests.ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
