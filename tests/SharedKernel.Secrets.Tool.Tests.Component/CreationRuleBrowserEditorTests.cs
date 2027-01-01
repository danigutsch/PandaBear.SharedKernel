using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.Secrets.Review;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the policy editor with the normal version-one parser and exact bytes from disk.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class CreationRuleBrowserEditorTests
{
    [Fact]
    public async Task Existing_policy_larger_than_one_mebibyte_is_refused_before_display()
    {
        // Arrange
        using var root = SecretsToolScenario.WithOneRecipient();
        string path = Path.Join(root.Root, SecretsConfigurationFile.RelativePath);
        const int excessive = 1024 * 1024 + 1;
        using (var stream = File.OpenWrite(path))
        {
            stream.SetLength(excessive);
        }

        // Act
        var result = await Engine(root.Root).EditCreationRules(
            static _ => throw new InvalidOperationException("The oversized policy was displayed."), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("size", StringComparison.OrdinalIgnoreCase);
        new FileInfo(path).Length.ShouldBe(excessive);
    }

    [Theory]
    [InlineData('x', 1048577)]
    [InlineData('金', 400000)]
    [InlineData('\ud800', 1)]
    public async Task Invalid_utf8_or_excessive_policy_edits_leave_the_original_bytes(char character, int count)
    {
        // Arrange
        var config = TestRecipients.Config(1, TestRecipients.First);
        using var root = SecretsToolScenario.Configured(config);
        var token = TestContext.Current.CancellationToken;
        string path = Path.Join(root.Root, SecretsConfigurationFile.RelativePath);
        var before = await File.ReadAllBytesAsync(path, token);

        // Act
        var result = await Engine(root.Root).EditCreationRules(_ => new string(character, count), token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var after = await File.ReadAllBytesAsync(path, token);
        after.ShouldBe(before);
    }

    [Fact]
    public async Task Cancel_invalid_rules_concurrent_change_and_retry_preserve_the_reviewed_file()
    {
        // Arrange
        string original = TestRecipients.Config(1, TestRecipients.First);
        var candidate = JsonNode.Parse(TestRecipients.Config(2, TestRecipients.First, TestRecipients.Second))!.AsObject();
        candidate["creationRules"]!.AsArray().Add(JsonNode.Parse(original)!["creationRules"]![0]!.DeepClone());
        string replacement = candidate.ToJsonString();
        using var root = SecretsToolScenario.Configured(original);
        using var errors = new InvariantStringWriter();
        var repository = new SecretsRepository(root.Root, new SecretsPrograms
        {
            Runner = ScriptedToolRunner.Unused(),
            ExecutableResolver = new ExecutableMap(),
            Age = static () => throw new NotSupportedException(),
            Sops = static () => throw new NotSupportedException(),
        });
        var token = TestContext.Current.CancellationToken;
        string policy = Path.Combine(root.Root, SecretsConfigurationFile.RelativePath);
        var bom = new UTF8Encoding(true, true);
        await File.WriteAllTextAsync(policy, original, bom, token);
        var originalBytes = await File.ReadAllBytesAsync(policy, token);

        // Act
        var cancel = await CreationRuleBrowserEditor.Run(repository, (_, text) => { text.ShouldBe(original); return null; }, errors, token);

        // Assert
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
        var rules = await SecretsConfigurationFile.Read(root.Root, token);
        rules.Rules.Count.ShouldBe(2);
        rules.FirstMatchPath("secrets/document.sops.yaml").ShouldNotBeNull().MinimumRecipients.ShouldBe(2);
        Directory.EnumerateFiles(Path.GetDirectoryName(policy)!).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Missing_or_malformed_policy_is_refused_before_display()
    {
        // Arrange
        using var root = SecretsToolScenario.Unconfigured();
        using var errors = new InvariantStringWriter();
        var repository = new SecretsRepository(root.Root, new SecretsPrograms
        {
            Runner = ScriptedToolRunner.Unused(),
            ExecutableResolver = new ExecutableMap(),
            Age = static () => throw new NotSupportedException(),
            Sops = static () => throw new NotSupportedException(),
        });
        var token = TestContext.Current.CancellationToken;

        // Act
        var missing = await CreationRuleBrowserEditor.Run(repository, static (_, _) => throw new NotSupportedException(), errors, token);

        // Assert
        missing.ShouldBe(2);
        root.Write(SecretsConfigurationFile.RelativePath, "{\"unrecognized\":\"synthetic marker\"}");
        var invalid = await CreationRuleBrowserEditor.Run(repository, static (_, _) => throw new NotSupportedException(), errors, token);
        invalid.ShouldBe(2);
        errors.ToString().ShouldNotContain("synthetic marker", StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            using var outside = new TemporaryDirectory();
            string other = Path.Combine(outside.Path, "unrelated.json");
            var untouched = TestRecipients.Config(1, TestRecipients.First);
            await File.WriteAllTextAsync(other, untouched, token);
            string policy = Path.Combine(root.Root, SecretsConfigurationFile.RelativePath);
            File.Delete(policy);
            File.CreateSymbolicLink(policy, other);
            var linked = await CreationRuleBrowserEditor.Run(repository, static (_, _) => throw new NotSupportedException(), errors, token);
            linked.ShouldBe(2);
            var contents = await File.ReadAllTextAsync(other, token);
            contents.ShouldBe(untouched);
        }
    }
}
