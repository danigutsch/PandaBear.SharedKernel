namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards that the key comments of an allowed signers file follow one naming pattern.</summary>
public sealed class SignerLabelVerifierTests
{
    private const string Key = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIFIXTUREFIXTUREFIXTUREFIXTUREFIXTUREFIXTURE";

    // {0} is a fixture key. The expected error is the full text, or empty when the check passes.
    [Theory]
    [InlineData("agents@{name}", null, "one {0} agents@alpha\ntwo {0} agents@beta\n", 0, "")]
    [InlineData("agents@{name}", null, "\"quoted principal\" namespaces=\"git\",valid-before=\"20261025Z\" {0} agents@alpha\r\n", 0, "")]
    [InlineData("agents@{name}", null, "# note\n\n  \tone\t{0} agents@alpha\n", 0, "")]
    [InlineData("agents@{name}", null, "one cert-authority {0} agents@alpha\n", 0, "")]
    [InlineData("agents@{name}", null, "one {0}\n", 1, "Line 1: has no comment; expected agents@{name}\n")]
    [InlineData("agents@{name}", null, "one {0} agents@\n", 1, "Line 1: has a comment that does not follow the pattern; expected agents@{name}\n")]
    [InlineData("agents@{name}", null, "one {0} alpha\ntwo {0} agents@a b\n", 1,
        "Line 1: has a comment that does not follow the pattern; expected agents@{name}\n"
        + "Line 2: has a comment that does not follow the pattern; expected agents@{name}\n")]
    [InlineData("agents@{name}", null, "one {0} agents@alpha\ntwo {0} agents@alpha\n", 1,
        "Line 2: repeats the name of line 1; expected a unique agents@{name}\n")]
    [InlineData("agents@{name}", null, "one {0} agents@alpha\nbroken line\n\"open {0} agents@x\n", 1,
        "Line 2: not a valid signer record.\nLine 3: not a valid signer record.\n")]
    [InlineData("agents@{name}", null, "one namespaces=\"git\" agents@alpha\n", 1, "Line 1: not a valid signer record.\n")]
    [InlineData("agents@{name}", "agent*", "person {0} Person Name\nx,agent-a {0} agents@alpha\n", 0, "")]
    [InlineData("agents@{name}", "agent?", "person {0} Person\nagent1 {0} wrong\n", 1,
        "Line 2: has a comment that does not follow the pattern; expected agents@{name}\n")]
    [InlineData("agents@{name}", "nobody*", "one {0} agents@alpha\n", 1, "No record is selected by the principal glob.\n")]
    [InlineData("agents@{name}", null, "# only a comment\n", 1, "No record is selected by the principal glob.\n")]
    [InlineData("agents@", null, "one {0} agents@alpha\n", 1, "The pattern must contain {name} exactly once.\n")]
    [InlineData("{name}@{name}", null, "one {0} a@a\n", 1, "The pattern must contain {name} exactly once.\n")]
    public async Task Each_selected_record_must_follow_the_pattern(string pattern, string? glob, string signers, int exitCode, string expectedError)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(signers);
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "allowed_signers");
        await File.WriteAllTextAsync(path, signers.Replace("{0}", Key, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await SignerLabelVerifier.Run(path, pattern, glob, output, error, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(exitCode, error.ToString());
        error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).ShouldBe(expectedError);
        var written = output.ToString() + error.ToString();
        written.ShouldNotContain("AAAAC3", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("directory")]
    [InlineData("invalid-utf8")]
    [InlineData("too-large")]
    public async Task An_unreadable_file_cannot_be_checked(string kind)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "allowed_signers");
        switch (kind)
        {
            case "directory":
                Directory.CreateDirectory(path);
                break;
            case "invalid-utf8":
                await File.WriteAllBytesAsync(path, [0xC3, 0x28], TestContext.Current.CancellationToken);
                break;
            case "too-large":
                await File.WriteAllBytesAsync(path, new byte[(1024 * 1024) + 1], TestContext.Current.CancellationToken);
                break;
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await SignerLabelVerifier.Run(path, "agents@{name}", principalGlob: null, output, error, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(2);
        error.ToString().ShouldContain("Cannot read the allowed signers file.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_argument_is_rejected()
    {
        // Arrange
        using var output = new InvariantStringWriter();
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        Func<Task> run = async () => await SignerLabelVerifier.Run("path", pattern: null!, principalGlob: null, output, output, cancellationToken);
        var exception = await run.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("pattern");
    }
}
