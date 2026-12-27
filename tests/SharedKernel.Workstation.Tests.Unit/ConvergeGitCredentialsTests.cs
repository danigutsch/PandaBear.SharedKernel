using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that <see cref="WorkstationConverge"/> gives the declared values of a document to the credential helper of Git.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeGitCredentialsTests
{
    private readonly FakeDocuments _documents = new();

    [LinuxFact]
    public async Task An_apply_gives_the_credential_to_git_and_a_plan_knows_the_delivery_afterwards()
    {
        // Arrange
        using var host = _documents.Host(GitCredentials).WithCredentialStore();

        // Act
        var before = await host.Plan();
        var report = await host.Apply();
        var after = await host.Plan();

        // Assert
        Outcomes(before).ShouldBe(["git-credentials: Changes"]);
        before.NotCompared.ShouldBe(["git-credentials"]);
        Outcomes(report).ShouldBe(["git-credentials: Applied"]);
        report.Verification.ShouldNotBeNull().IsComplete.ShouldBeTrue();
        var kept = await File.ReadAllTextAsync(host.KeptCredentials, TestContext.Current.CancellationToken);
        kept.ShouldBe($"https://someone:{Secret}@forge.example.invalid\n");
        Outcomes(after).ShouldBe(["git-credentials: Satisfied"]);
        after.NotCompared.ShouldBeEmpty();
        _documents.Contents.ShouldAllSatisfy(static content => content.ShouldAllSatisfy(static value => value.ShouldBe((byte)0)));
    }

    [LinuxFact]
    public async Task The_credential_waits_for_the_home_files_that_can_install_its_helper()
    {
        // Arrange
        using var host = _documents.Host(GitCredentials, HomeFiles).WithCredentialStore();

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["home-files: Applied", "git-credentials: Applied"]);
    }

    [LinuxTheory]
    [InlineData("""{ "token": "" }""", "The member token of the decrypted document must be a text that is not empty and has no control character.")]
    [InlineData("""{ "other": "value" }""", "The decrypted document has no member token.")]
    public async Task A_document_without_a_usable_password_changes_nothing(string document, string problem)
    {
        // Arrange
        using var host = _documents.Host(GitCredentials, HomeFiles).WithCredentialStore();
        _documents.GitCredentials = document;

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe($"The document of gitCredentials is not valid: {problem}");
        host.KeptCredentials.ShouldNotExistAsFile();
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task A_credential_without_a_declared_document_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(GitCredentials) { ReadDocuments = _documents.Read };

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.ShouldBeEmpty();
        report.Notes.ShouldBe(["git-credentials: not run by converge, because it needs a decrypted document"]);
        _documents.Reads.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_elevated_run_blocks_the_credential_and_reads_no_document()
    {
        // Arrange
        using var host = _documents.Host(GitCredentials).WithCredentialStore();
        host.IsElevated = true;

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.ShouldHaveSingleItem().Observed.Kind.ShouldBe(ObservationKind.Blocked);
        _documents.Reads.ShouldBeEmpty();
    }
}
