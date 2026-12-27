using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests that <c>converge</c> decrypts the document of <c>gitCredentials</c> and gives its value to the credential helper of Git.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeGitCredentialsCommandTests : IDisposable
{
    private const string Sections = """
        "gitCredentials": { "receipt": "credentials-receipt", "credentials": [{ "address": "https://forge.example.invalid", "userName": "someone", "member": "token" }] },
        "documents": { "gitCredentials": { "file": "hosts/example.sops.json", "member": "applications" } }
        """;

    private readonly ConvergeScenario _host = new(Sections);
    private readonly EncryptedDocuments _documents;

    /// <summary>Creates a host with encrypted documents.</summary>
    public ConvergeGitCredentialsCommandTests() => _documents = new EncryptedDocuments(_host.Harness);

    [LinuxFact]
    public async Task An_apply_decrypts_the_file_gives_git_the_credential_and_prints_no_value()
    {
        // Arrange
        var kept = Path.Join(_host.Harness.Root, "kept");
        _host.Harness.Write(".gitconfig", $"[credential]\n\thelper =\n\thelper = store --file {kept}\n");

        // Act
        var before = await _host.Plan();
        var apply = await _host.Apply([.. _documents.Identity]);
        var after = await _host.Plan();

        // Assert
        Outcomes(before).ShouldBe(["git-credentials: not compared, needs the document"]);
        apply.ShouldSucceedQuietly();
        Outcomes(apply).ShouldBe(["git-credentials: applied"]);
        var credential = await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken);
        credential.ShouldBe($"https://someone:{EncryptedDocuments.Secret}@forge.example.invalid\n");
        apply.Output.ShouldNotContain(EncryptedDocuments.Secret, StringComparison.Ordinal);
        _documents.Sops.Files.Count.ShouldBe(1);
        _documents.Decrypted.ShouldAllSatisfy(static decrypted => decrypted.IsDisposed.ShouldBeTrue());
        Outcomes(after).ShouldBe(["git-credentials: matches"]);
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();
}
