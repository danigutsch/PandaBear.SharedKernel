using System.Text;
using System.Text.Json.Nodes;
using static SharedKernel.Secrets.Tool.Tests.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests;

/// <summary>Exercises the policy editor with the normal version-one parser and exact bytes from disk.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class CreationRuleBrowserEditorTests
{
    [Fact]
    public async Task Cancel_invalid_rules_concurrent_change_and_retry_preserve_the_reviewed_file()
    {
        string original = TestRecipients.Config(1, TestRecipients.First);
        var candidate = JsonNode.Parse(TestRecipients.Config(2, TestRecipients.First, TestRecipients.Second))!.AsObject();
        candidate["creationRules"]!.AsArray().Add(JsonNode.Parse(original)!["creationRules"]![0]!.DeepClone());
        string replacement = candidate.ToJsonString();
        using var root = CreateRepository(original);
        using var errors = new InvariantStringWriter();
        var repository = new SecretsRepository(root.Path, new SecretsPrograms
        {
            Runner = ScriptedToolRunner.Unused(),
            ExecutableResolver = new ExecutableMap(),
            Age = static () => throw new NotSupportedException(),
            Sops = static () => throw new NotSupportedException(),
        });
        var token = TestContext.Current.CancellationToken;
        string policy = Path.Combine(root.Path, SecretsConfigurationFile.RelativePath);
        var bom = new UTF8Encoding(true, true);
        await File.WriteAllTextAsync(policy, original, bom, token);
        var originalBytes = await File.ReadAllBytesAsync(policy, token);

        var cancel = await CreationRuleBrowserEditor.Run(repository, (_, text) => { text.ShouldBe(original); return null; }, errors, token);
        cancel.ShouldBe(0);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var interrupted = async () => await CreationRuleBrowserEditor.Run(repository, (_, _) =>
        {
            cancellation.Cancel();
            return replacement;
        }, errors, cancellation.Token);
        await interrupted.ShouldThrowAssignableTo<OperationCanceledException>();
        var invalid = await CreationRuleBrowserEditor.Run(repository, (_, _) => TestRecipients.Config(2, TestRecipients.First), errors, token);
        invalid.ShouldBe(2);
        var malformed = await CreationRuleBrowserEditor.Run(repository, (_, _) => "{\"version\":1,\"version\":1,\"creationRules\":[]}", errors, token);
        malformed.ShouldBe(2);
        var retained = await File.ReadAllBytesAsync(policy, token);
        retained.ShouldBe(originalBytes);

        var theirs = original + "\n";
        var stale = await CreationRuleBrowserEditor.Run(repository, (_, _) =>
        {
            File.WriteAllText(policy, theirs, bom);
            return replacement;
        }, errors, token);
        stale.ShouldBe(2);
        var preserved = await File.ReadAllTextAsync(policy, token);
        preserved.ShouldBe(theirs);
        var retry = await CreationRuleBrowserEditor.Run(repository, (_, text) => { text.ShouldBe(theirs); return replacement; }, errors, token);
        retry.ShouldBe(0);
        var published = await File.ReadAllBytesAsync(policy, token);
        published.ShouldBe([.. bom.GetPreamble(), .. bom.GetBytes(replacement)]);
        var rules = await SecretsConfigurationFile.Read(root.Path, token);
        rules.Rules.Count.ShouldBe(2);
        rules.FirstMatchPath("secrets/document.sops.yaml").ShouldNotBeNull().MinimumRecipients.ShouldBe(2);
        Directory.EnumerateFiles(Path.GetDirectoryName(policy)!).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Missing_or_malformed_policy_is_refused_before_display()
    {
        using var root = CreateRepository(null);
        using var errors = new InvariantStringWriter();
        var repository = new SecretsRepository(root.Path, new SecretsPrograms
        {
            Runner = ScriptedToolRunner.Unused(),
            ExecutableResolver = new ExecutableMap(),
            Age = static () => throw new NotSupportedException(),
            Sops = static () => throw new NotSupportedException(),
        });
        var token = TestContext.Current.CancellationToken;
        var missing = await CreationRuleBrowserEditor.Run(repository, static (_, _) => throw new NotSupportedException(), errors, token);
        missing.ShouldBe(2);
        WriteFile(root.Path, SecretsConfigurationFile.RelativePath, "{\"unrecognized\":\"synthetic marker\"}");
        var invalid = await CreationRuleBrowserEditor.Run(repository, static (_, _) => throw new NotSupportedException(), errors, token);
        invalid.ShouldBe(2);
        errors.ToString().ShouldNotContain("synthetic marker", StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            using var outside = new TemporaryDirectory();
            string other = Path.Combine(outside.Path, "unrelated.json");
            var untouched = TestRecipients.Config(1, TestRecipients.First);
            await File.WriteAllTextAsync(other, untouched, token);
            string policy = Path.Combine(root.Path, SecretsConfigurationFile.RelativePath);
            File.Delete(policy);
            File.CreateSymbolicLink(policy, other);
            var linked = await CreationRuleBrowserEditor.Run(repository, static (_, _) => throw new NotSupportedException(), errors, token);
            linked.ShouldBe(2);
            var contents = await File.ReadAllTextAsync(other, token);
            contents.ShouldBe(untouched);
        }
    }
}
