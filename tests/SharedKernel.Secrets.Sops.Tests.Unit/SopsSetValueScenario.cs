namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>A <c>sops set</c> call against a fake process runner that answers the version query, with a YAML document and a reference to set.</summary>
internal sealed class SopsSetValueScenario
{
    private SopsSetValueScenario(FakeToolRunner runner, string version)
    {
        Runner = runner;
        Tool = new ProcessSopsTool(new VersionAnsweringRunner(runner, version), "/usr/local/bin/sops");
    }

    /// <summary>Gets the runner that sees every request except the version query.</summary>
    public FakeToolRunner Runner { get; }

    /// <summary>Gets the adapter under test.</summary>
    public ProcessSopsTool Tool { get; }

    /// <summary>Gets a YAML document encrypted to the first test recipient.</summary>
    public byte[] Document { get; } = EncryptedDocuments.YamlForFirstRecipient();

    /// <summary>Gets the reference to the value to set.</summary>
    public SecretRef Reference { get; } = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

    /// <summary>A sops that is new enough and succeeds.</summary>
    public static SopsSetValueScenario Succeeding() => new(FakeToolRunner.Succeeding(), "sops 3.13.0 (latest)\n");

    /// <summary>A sops that is new enough and exits with <paramref name="exitCode"/> and <paramref name="standardError"/>.</summary>
    public static SopsSetValueScenario Failing(int exitCode, string standardError) => new(FakeToolRunner.Failing(exitCode, standardError), "sops 3.13.0 (latest)\n");

    /// <summary>A sops that answers the version query with <paramref name="version"/>, and would succeed otherwise.</summary>
    public static SopsSetValueScenario ReportingVersion(string version) => new(FakeToolRunner.Succeeding(), version);
}
