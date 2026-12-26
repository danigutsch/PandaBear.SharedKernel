using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>Tests the import of the key that GitHub signs commits with.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class GitHubWebFlowKeyTests
{
    private const string OlderFingerprint = "5DE3E0509C47EA3CF04A42D34AEE18F83AFDEB23";
    private const string UnknownFingerprint = "0000000000000000000000000000000000000000";
    private const string CertifyCommand = "gpg --quick-lsign-key " + GitHubWebFlowKey.Fingerprint;

    [UnixFact]
    public async Task A_preview_imports_nothing()
    {
        // Arrange
        using var keyring = new WebFlowKeyring(GitHubWebFlowKey.Fingerprint);

        // Act
        var run = await keyring.Import(apply: false);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("preview: Import", StringComparison.Ordinal);
        keyring.Imported.ShouldBeFalse();
    }

    [UnixFact]
    public async Task Applying_imports_the_checked_bytes_and_only_names_the_certification()
    {
        // Arrange
        using var keyring = new WebFlowKeyring(GitHubWebFlowKey.Fingerprint);

        // Act
        var run = await keyring.Import(apply: true);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, "The key is not certified yet. " + run.Error);
        run.Output.ShouldContain(CertifyCommand, StringComparison.Ordinal);
        keyring.ImportedTheCheckedBytes.ShouldBeTrue("A file that changes after the check must not be imported.");
        keyring.Calls.ShouldNotContain(static call => call.Contains("sign", StringComparison.Ordinal), "The owner of the keyring certifies the key.");
        keyring.Environment.ShouldNotContain(static line => line.Contains("credential-marker", StringComparison.Ordinal), "gpg needs no forge token.");
    }

    [UnixFact]
    public async Task A_program_of_the_checkout_around_the_key_file_never_starts()
    {
        // Arrange
        using var keyring = new WebFlowKeyring(GitHubWebFlowKey.Fingerprint);
        keyring.BecomeCheckout();

        // Act
        var run = await keyring.Import(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The program gpg is inside the repository");
        keyring.Ran.ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(GitHubWebFlowKey.Fingerprint)]
    [InlineData(OlderFingerprint, GitHubWebFlowKey.Fingerprint)]
    [InlineData(GitHubWebFlowKey.Fingerprint, OlderFingerprint)]
    public async Task A_file_with_the_current_key_and_no_unknown_one_is_imported(params string[] fingerprints)
    {
        // Arrange
        using var keyring = new WebFlowKeyring(fingerprints);

        // Act
        var run = await keyring.Import(apply: true);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain(CertifyCommand, StringComparison.Ordinal);
        keyring.ImportedTheCheckedBytes.ShouldBeTrue();
    }

    [UnixTheory]
    [InlineData(OlderFingerprint)]
    [InlineData(UnknownFingerprint)]
    [InlineData("B5690EEEBB952194")]
    [InlineData(GitHubWebFlowKey.Fingerprint, UnknownFingerprint)]
    [InlineData(OlderFingerprint, GitHubWebFlowKey.Fingerprint, UnknownFingerprint)]
    [InlineData]
    public async Task A_file_without_the_current_key_or_with_an_unknown_one_is_refused(params string[] fingerprints)
    {
        // Arrange
        using var keyring = new WebFlowKeyring(fingerprints);

        // Act
        var run = await keyring.Import(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Nothing was imported.");
        keyring.Imported.ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("f", ToolExitCodes.Success)]
    [InlineData("u", ToolExitCodes.Success)]
    [InlineData("-", ToolExitCodes.Failed)]
    [InlineData("r", ToolExitCodes.NoResult)]
    [InlineData("e", ToolExitCodes.NoResult)]
    public async Task A_key_in_the_keyring_is_judged_by_its_certification(string validity, int expected)
    {
        // Arrange
        using var keyring = new WebFlowKeyring(GitHubWebFlowKey.Fingerprint);
        keyring.Hold(validity);

        // Act
        var run = await keyring.Import(apply: true);

        // Assert
        run.ExitCode.ShouldBe(expected, run.Error);
        keyring.Imported.ShouldBeFalse();
    }

    [Fact]
    public void A_file_with_a_secret_key_is_not_the_public_key()
    {
        // Arrange
        var listing = WebFlowKeyring.Listing("-", GitHubWebFlowKey.Fingerprint) + "sec:-:255:22:B5690EEEBB952194:1:2:\n";

        // Act
        var isAccepted = GitHubWebFlowKey.HoldsOnlyPinnedKeys(listing);

        // Assert
        isAccepted.ShouldBeFalse();
    }

    [Fact]
    public void A_primary_key_without_a_fingerprint_is_not_judged_by_the_next_one()
    {
        // Arrange
        var listing = "pub:-:255:22:0000000000000000:1:2:::-:::sc::::::23::0:\n" + WebFlowKeyring.Listing("-", GitHubWebFlowKey.Fingerprint);

        // Act
        var isAccepted = GitHubWebFlowKey.HoldsOnlyPinnedKeys(listing);

        // Assert
        isAccepted.ShouldBeFalse();
    }
}
