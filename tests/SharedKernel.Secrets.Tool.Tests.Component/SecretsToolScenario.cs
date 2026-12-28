using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>A temporary repository in a named starting state, removed on disposal, that runs the tool against itself.</summary>
internal sealed class SecretsToolScenario : IDisposable
{
    /// <summary>The secret file a rule of every starting state with recipients covers.</summary>
    public const string SecretFile = "secrets/app.sops.yaml";

    private readonly TemporaryDirectory directory;

    private SecretsToolScenario(string? configuration) => directory = CreateRepository(configuration);

    /// <summary>Gets the repository root.</summary>
    public string Root => directory.Path;

    /// <summary>A repository without a configuration file.</summary>
    public static SecretsToolScenario Unconfigured() => new(configuration: null);

    /// <summary>A repository with <paramref name="configuration"/> as its configuration file.</summary>
    public static SecretsToolScenario Configured(string configuration) => new(configuration);

    /// <summary>A repository whose rule for <c>secrets/</c> requires <see cref="TestRecipients.First"/> alone.</summary>
    public static SecretsToolScenario WithOneRecipient() => new(TestRecipients.Config(1, TestRecipients.First));

    /// <summary>A repository whose rule for <c>secrets/</c> requires <see cref="TestRecipients.First"/> and <see cref="TestRecipients.Second"/>.</summary>
    public static SecretsToolScenario WithTwoRecipients() => new(TestRecipients.Config(2, TestRecipients.First, TestRecipients.Second));

    /// <summary>A repository with a rule for two recipients and <see cref="SecretFile"/> encrypted to them.</summary>
    public static SecretsToolScenario WithEncryptedSecret()
    {
        var repository = WithTwoRecipients();
        repository.Write(SecretFile, TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        return repository;
    }

    /// <summary>Gets the full path of a repository file, given with <c>/</c> separators.</summary>
    public string PathOf(string relativePath) => Path.Combine(Root, relativePath);

    /// <summary>Writes a repository file, creating its directories.</summary>
    public void Write(string relativePath, string content) => WriteFile(Root, relativePath, content);

    /// <summary>Reads a repository file as text.</summary>
    public async Task<string> Read(string relativePath) => await ReadText(Root, relativePath);

    /// <summary>Runs <paramref name="arguments"/> with <c>--root</c> set to this repository and no program allowed to start.</summary>
    public async Task<ToolRun> Run(params string[] arguments) => await Run(ScriptedToolRunner.Unused(), arguments);

    /// <summary>Runs <paramref name="arguments"/> with <c>--root</c> set to this repository and programs started by <paramref name="runner"/>.</summary>
    public async Task<ToolRun> Run(IToolRunner runner, params string[] arguments) => await Start(runner, ResolveAll, standardInput: null, arguments);

    /// <summary>Like <see cref="Run(IToolRunner, string[])"/>, with <paramref name="standardInput"/> as the UTF-8 standard input.</summary>
    public async Task<ToolRun> RunWithInput(IToolRunner runner, string standardInput, params string[] arguments) =>
        await Start(runner, ResolveAll, System.Text.Encoding.UTF8.GetBytes(standardInput), arguments);

    /// <summary>Runs <paramref name="arguments"/> with <c>--root</c> set to this repository on a host where no program is found.</summary>
    public async Task<ToolRun> RunWithoutPrograms(params string[] arguments) =>
        await Start(ScriptedToolRunner.Unused(), ResolveNone, standardInput: null, arguments);

    /// <summary>Runs <c>recipients check</c> on <see cref="SecretFile"/> with <paramref name="options"/>.</summary>
    public async Task<ToolRun> CheckRecipients(IToolRunner runner, params string[] options) =>
        await Run(runner, ["recipients", "check", SecretFile, .. options]);

    /// <summary>Runs <paramref name="arguments"/> from the repository root with the programs installed on this host.</summary>
    public async Task<ToolRun> RunInstalled(IToolRunner runner, params string[] arguments) =>
        await SecretsToolHarness.Run(Root, runner, RealPrograms.Find, standardInput: null, variables: null, arguments);

    /// <summary>Like <see cref="RunInstalled"/>, with <paramref name="standardInput"/> as standard input.</summary>
    public async Task<ToolRun> RunInstalledWithInput(IToolRunner runner, byte[] standardInput, params string[] arguments) =>
        await SecretsToolHarness.Run(Root, runner, RealPrograms.Find, standardInput, variables: null, arguments);

    /// <summary>Replaces the configuration with one rule that requires <paramref name="minimum"/> of <paramref name="recipients"/>.</summary>
    public async Task RequireRecipients(int minimum, params string[] recipients)
    {
        Directory.CreateDirectory(PathOf(".config"));
        await File.WriteAllTextAsync(PathOf(".config/sharedkernel-secrets.json"), TestRecipients.Config(minimum, recipients), TestContext.Current.CancellationToken);
    }

    /// <summary>Writes a registry file of version 1 that declares <paramref name="entries"/>, each a JSON object.</summary>
    public void DeclareCredentials(params string[] entries) =>
        Write(".config/sharedkernel-secrets-registry.json", $$"""{"version":1,"credentials":[{{string.Join(",", entries)}}]}""");

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    private async Task<ToolRun> Start(IToolRunner runner, Func<string, string?> resolve, byte[]? standardInput, string[] arguments) =>
        await SecretsToolHarness.Run(Root, runner, resolve, standardInput, variables: null, [.. arguments, "--root", Root]);
}
