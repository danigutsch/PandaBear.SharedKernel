using SharedKernel.Processes;
using SharedKernel.Secrets.Age;

namespace SharedKernel.Secrets.Tool.Tests;

/// <summary>Exercises the browser presenter with native age and independently generated identities.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class AgeBrowserEditorTests
{
    /// <summary>Gets whether native age and keygen are available.</summary>
    public static bool AgeAvailable => RealPrograms.Find("age") is not null && RealPrograms.Find("age-keygen") is not null;

    [Fact]
    public void The_output_audience_starts_empty_and_requires_distinct_public_recipients()
    {
        AgeRecipientsDialog.Parse(string.Empty).IsFailure.ShouldBeTrue();
        AgeRecipientsDialog.Parse($"{TestRecipients.First}, {TestRecipients.First}").IsFailure.ShouldBeTrue();
        AgeRecipientsDialog.Parse($"{TestRecipients.First},").IsFailure.ShouldBeTrue();
        AgeRecipientsDialog.Parse($"{TestRecipients.First}, {TestRecipients.Second}").Value.Count.ShouldBe(2);
    }

    [Fact(SkipUnless = nameof(AgeAvailable), Skip = "Requires age and age-keygen.")]
    public async Task Reveal_cancel_stale_save_and_retry_preserve_the_ciphertext_and_confirmed_audience()
    {
        using var directory = new TemporaryDirectory();
        using var errors = new InvariantStringWriter();
        var token = TestContext.Current.CancellationToken;
        var runner = new SystemToolRunner();
        var executable = Path.Combine(directory.Path, Path.GetFileName(RealPrograms.Find("age")!));
        File.Copy(RealPrograms.Find("age")!, executable);
        var provider = new ProcessAgeTool(runner, executable, RealPrograms.Find("age-keygen")!);
        var repo = new SecretsRepository(directory.Path, new SecretsPrograms
        {
            Runner = runner,
            ExecutableResolver = PathExecutableResolver.Default,
            Age = () => provider,
            Sops = () => throw new InvalidOperationException("Unexpected SOPS call."),
        });
        var originalReader = AgeIdentityRef.Create(Path.Combine(directory.Path, "first.key")).Value;
        var replacementReader = AgeIdentityRef.Create(Path.Combine(directory.Path, "next.key")).Value;
        var first = await provider.GenerateIdentity(originalReader, token);
        var next = await provider.GenerateIdentity(replacementReader, token);
        var audience = AgeRecipientSet.Create([next.Value]).Value;
        const string file = "sample.age";
        var disk = Path.Combine(directory.Path, file);
        using var raw = await runner.Run(new ToolRequest(RealPrograms.Find("age")!, ["-r", first.Value.Value], standardInput: "synthetic note"u8.ToArray()), token);
        raw.ExitCode.ShouldBe(0);
        byte[] binary = raw.StandardOutput.AsSpan().ToArray();
        await File.WriteAllBytesAsync(disk, binary, token);

        var git = Directory.CreateDirectory(Path.Combine(directory.Path, ".git"));
        await File.WriteAllBytesAsync(Path.Combine(git.FullName, file), binary, token);
        var internalFile = await repo.OpenAgeDocument(".git/" + file, originalReader, token);
        internalFile.IsFailure.ShouldBeTrue();
        var wrongSpelling = await repo.OpenAgeDocument("Sample.age", originalReader, token);
        wrongSpelling.IsFailure.ShouldBeTrue();

        var unopened = await AgeBrowserEditor.Run(repo, file, replacementReader, (_, _) => null, static () => throw new NotSupportedException(), errors, token);
        unopened.ShouldBe(0);
        var denied = await AgeBrowserEditor.Run(repo, file, replacementReader, (_, reveal) => reveal(), static () => throw new NotSupportedException(), errors, token);
        denied.ShouldBe(2);
        var cancelled = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => { reveal().ShouldBe("synthetic note"); return null; }, static () => throw new NotSupportedException(), errors, token);
        cancelled.ShouldBe(0);
        var refused = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => reveal() + " edited", () => null, errors, token);
        refused.ShouldBe(0);
        var retained = await File.ReadAllBytesAsync(disk, token);
        retained.ShouldBe(binary);

        var concurrent = await provider.Encrypt(AgeRecipientSet.Create([first.Value]).Value, "another writer"u8.ToArray(), token);
        var stale = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => reveal() + " edited", () =>
        {
            File.WriteAllText(disk, concurrent.Value);
            return audience;
        }, errors, token);
        stale.ShouldBe(2);
        var observed = await File.ReadAllTextAsync(disk, token);
        observed.ShouldBe(concurrent.Value);

        var configDir = Directory.CreateDirectory(Path.Combine(directory.Path, ".config"));
        var policy = Path.Combine(configDir.FullName, "sharedkernel-secrets.json");
        var rule = TestRecipients.Config(1, next.Value.Value).Replace("^secrets/", "^sample", StringComparison.Ordinal);
        await File.WriteAllTextAsync(policy, rule, token);
        var covered = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => reveal() + " edited", () => audience, errors, token);
        covered.ShouldBe(2);
        await File.WriteAllTextAsync(policy, "invalid config", token);
        var invalidPolicy = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => reveal() + " edited", () => audience, errors, token);
        invalidPolicy.ShouldBe(2);
        var afterRefusals = await File.ReadAllTextAsync(disk, token);
        afterRefusals.ShouldBe(concurrent.Value);
        File.Delete(policy);

        var unavailable = executable + ".parked";
        var failedEncryption = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => reveal() + " edited", () =>
        {
            File.Move(executable, unavailable);
            return audience;
        }, errors, token);
        failedEncryption.ShouldBe(2);
        var afterFailure = await File.ReadAllTextAsync(disk, token);
        afterFailure.ShouldBe(concurrent.Value);
        File.Move(unavailable, executable);

        var saved = await AgeBrowserEditor.Run(repo, file, originalReader, (_, reveal) => reveal() + " edited", () => audience, errors, token);
        saved.ShouldBe(0);
        var final = await File.ReadAllBytesAsync(disk, token);
        var decrypted = await provider.Decrypt(replacementReader, final, token);
        using var content = decrypted.Value;
        content.RevealUtf8().ShouldBe("another writer edited");
        var old = await provider.Decrypt(originalReader, final, token);
        old.IsFailure.ShouldBeTrue();
        errors.ToString().ShouldNotContain("another writer", StringComparison.Ordinal);
        errors.ToString().ShouldNotContain("synthetic note", StringComparison.Ordinal);
        File.Delete(executable);
        Directory.GetFiles(directory.Path).Length.ShouldBe(3);
    }
}
