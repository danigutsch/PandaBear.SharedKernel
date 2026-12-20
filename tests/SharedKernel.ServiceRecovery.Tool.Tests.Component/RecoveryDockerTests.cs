using System.Security.Cryptography;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Checks readback privacy, immutable image selection and rejection of unrelated native state.</summary>
public sealed class RecoveryDockerTests
{
    [Fact]
    public async Task Reads_private_repository_metadata_and_bytes_with_the_token_only_on_standard_input()
    {
        using var root = new TemporaryDirectory();
        var sha = new string('b', 40);
        var token = new string('a', 40);
        var runtime = new ScriptedDocker(root.Path, """{"private":true}""", $$"""{"type":"file","sha":"{{sha}}","content":"YWJj"}""");
        var instance = runtime.Instance();

        var signature = await instance.Docker.ReadBlob(instance.Forgejo, instance.Deployment.Backup, token, TestContext.Current.CancellationToken);

        signature.ShouldBe(sha + ":" + Convert.ToHexStringLower(SHA256.HashData("abc"u8)));
        runtime.Inputs.ShouldAllSatisfy(input => input.ShouldContain(token, StringComparison.Ordinal));
        foreach (var request in runtime.Requests)
        {
            request.Arguments.ShouldContain("--config");
            request.Arguments.ShouldContain("--noproxy");
            request.Arguments.ShouldNotContain(token);
            request.Environment.Values.ShouldNotContain(token);
        }
    }

    [Theory]
    [InlineData("""{"private":false}""", "")]
    [InlineData("""{"private":true}""", """{"type":"dir"}""")]
    [InlineData("native failure", "")]
    public async Task Rejects_public_incomplete_or_unavailable_repository_readback_without_echoing_native_data(string details, string file)
    {
        using var root = new TemporaryDirectory();
        var runtime = new ScriptedDocker(root.Path, details, file);
        var instance = runtime.Instance();
        var token = new string('a', 40);

        Func<Task> read = async () => await instance.Docker.ReadBlob(instance.Forgejo, instance.Deployment.Backup, token, TestContext.Current.CancellationToken);

        var failure = await read.ShouldThrow<RecoveryException>();
        failure.Message.ShouldNotContain(token, StringComparison.Ordinal);
        failure.Message.ShouldNotContain("private-value-omitted", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("abcdefghijklmnopabcdefghijklmnopabcdefgh")]
    public async Task Rejects_invalid_API_credential_before_starting_a_native_command(string token)
    {
        using var root = new TemporaryDirectory();
        var runtime = new ScriptedDocker(root.Path);
        var instance = runtime.Instance();

        Func<Task> read = async () => await instance.Docker.ReadBlob(instance.Forgejo, instance.Deployment.Backup, token, TestContext.Current.CancellationToken);

        await read.ShouldThrow<ArgumentException>();
        runtime.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    public async Task An_incomplete_native_running_state_cannot_authorize_restoration(string state)
    {
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, state);
        var site = scenario.Instance();

        Func<Task> read = async () => await site.IsRunning(TestContext.Current.CancellationToken);

        await read.ShouldThrow<RecoveryException>();
    }

    [Fact]
    public async Task Refuses_truncated_native_image_observations_even_when_both_are_empty()
    {
        using var root = new TemporaryDirectory();
        const string repository = "codeberg.org/forgejo/forgejo";
        var runtime = new ScriptedDocker(root.Path, repository + "@sha256:" + new string('a', 64), "", "");
        var site = runtime.Instance();

        Func<Task> check = async () => await site.Docker.CheckImage(site.Forgejo, "forge", repository, TestContext.Current.CancellationToken);

        await check.ShouldThrow<RecoveryException>();
    }

    [Theory]
    [InlineData("tag", false, false)]
    [InlineData("digest", false, false)]
    [InlineData("digest", true, true)]
    public async Task Uses_the_digest_from_the_reviewed_compose_artifact_and_compares_native_image_IDs(string pin, bool matches, bool accepted)
    {
        using var root = new TemporaryDirectory();
        const string repository = "codeberg.org/forgejo/forgejo";
        var image = pin == "tag" ? repository + ":stable" : repository + "@sha256:" + new string('c', 64);
        var nativeId = new string('d', 64);
        var runtime = new ScriptedDocker(root.Path, image, "sha256:" + nativeId, matches ? nativeId : new string('e', 64));
        var instance = runtime.Instance();

        var check = instance.Docker.CheckImage(instance.Forgejo, "forge", repository, TestContext.Current.CancellationToken);

        if (accepted)
        {
            var resolved = await check;
            resolved.ShouldBe(nativeId);
        }
        else
        {
            Func<Task> reject = async () => await check;
            await reject.ShouldThrow<RecoveryException>();
        }
    }
}
