using SharedKernel.Processes;
using SharedKernel.Secrets.Age;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>A disposable real age document, the engine that owns it, and its synthetic recipient and identity.</summary>
/// <param name="Repository">The repository with the local native age provider.</param>
/// <param name="Key">The independently generated identity file.</param>
/// <param name="Recipients">The selected fixture audience.</param>
internal sealed record NativeAgeSample(SecretsRepository Repository, AgeIdentityRef Key, AgeRecipientSet Recipients)
{
    /// <summary>Creates a synthetic identity and an actual encrypted sample for one disposable workflow.</summary>
    public static async Task<NativeAgeSample> Create(string root, byte[] bytes)
    {
        var token = TestContext.Current.CancellationToken;
        var runner = new SystemToolRunner();
        var provider = new ProcessAgeTool(runner, RealPrograms.Find("age")!, RealPrograms.Find("age-keygen")!);
        var key = AgeIdentityRef.Create(Path.Join(root, "sample.key")).Value;
        var generated = await provider.GenerateIdentity(key, token);
        var recipient = generated.Value;
        var recipients = AgeRecipientSet.Create([recipient]).Value;
        var repository = new SecretsRepository(root, new SecretsPrograms
        {
            Runner = runner,
            ExecutableResolver = PathExecutableResolver.Default,
            Age = () => provider,
            Sops = static () => throw new NotSupportedException(),
        });
        var encrypted = await provider.Encrypt(recipients, bytes, token);
        var ciphertext = encrypted.Value;
        await File.WriteAllTextAsync(Path.Join(root, "sample.age"), ciphertext, token);
        return new NativeAgeSample(repository, key, recipients);
    }
}
