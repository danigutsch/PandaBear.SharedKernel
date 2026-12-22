using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Exercises the recorded states a retry sees after the capture controller exits.</summary>
public sealed class CaptureRestartTests
{
    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task Resuming_an_unsealed_capture_reclaims_sensitive_files_and_preserves_a_running_writer(string running)
    {
        // Arrange
        string[] results = running == "true" ? ["t", running, "CONTAINER ID", "", ""] : ["t", running, "", "CONTAINER ID", "", ""];
        using var runtime = new ScriptedDocker(results);
        var journal = new CaptureJournal(runtime.Instance(), Path.Join(runtime.Root, "test.age"), false, Guid.NewGuid().ToString("N"), "");
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(journal.Pending, "partial", ct);

        // Act
        await journal.ResumeUnsealed(ct);

        // Assert
        File.Exists(journal.Pending).ShouldBeFalse();
        runtime.Requests.Count(request => request.Arguments.Contains("start")).ShouldBe(running == "true" ? 0 : 1);
        runtime.Requests[^1].Arguments[^1].ShouldContain("DELETE FROM", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_database_connection_policy_prevents_unsealed_recovery()
    {
        // Arrange
        using var runtime = new ScriptedDocker("f");
        var journal = new CaptureJournal(runtime.Instance(), Path.Join(runtime.Root, "test.age"), false, Guid.NewGuid().ToString("N"), "");

        // Act
        Func<Task> resume = async () => await journal.ResumeUnsealed(TestContext.Current.CancellationToken);

        // Assert
        await resume.ShouldThrow<RecoveryException>();
        runtime.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("correct", "true", "", true)]
    [InlineData("correct", "true", "digest", true)]
    [InlineData("other", "true", "", false)]
    [InlineData("correct", "false", "", false)]
    [InlineData("correct", "true", "truncated", false)]
    [InlineData("correct", "true", "nonhex", false)]
    public async Task Reopens_only_the_original_archive_and_fencing_intent(string output, string mode, string recordedDigest, bool accepted)
    {
        // Arrange
        using var runtime = new ScriptedDocker();
        var path = Path.Join(runtime.Root, "recovery.age");
        var operation = Guid.NewGuid().ToString("N");
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(output == "correct" ? path : "unrelated")));
        var digest = recordedDigest switch { "digest" => new string('a', 64), "nonhex" => new string('g', 64), _ => recordedDigest };
        runtime.Respond("t", $"{operation}:{key}:{mode}:{digest}");
        var target = runtime.Instance();

        // Act
        var read = CaptureJournal.Find(target, path, true, TestContext.Current.CancellationToken);

        // Assert
        if (accepted)
        {
            var saved = await read;
            var journal = saved.ShouldNotBeNull();
            journal.Operation.ShouldBe(operation);
            journal.Digest.ShouldBe(digest);
        }
        else
        {
            Func<Task> reject = async () => await read;
            await reject.ShouldThrow<RecoveryException>();
        }
    }

    [Fact]
    public async Task A_published_backup_retry_resumes_a_stopped_writer_without_overwriting_its_ciphertext()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var runtime = new ScriptedDocker("false", "", "");
        var path = Path.Join(runtime.Root, "already-published.age");
        await File.WriteAllBytesAsync(path, [1, 2, 3], ct);
        var journal = new CaptureJournal(runtime.Instance(), path, false, Guid.NewGuid().ToString("N"), await RecoveryFence.Digest(path, ct));

        await journal.Publish(ct);

        // Act
        var bytes = await File.ReadAllBytesAsync(path, ct);

        // Assert
        bytes.ShouldBe(new byte[] { 1, 2, 3 });
        runtime.Requests[1].Arguments.ShouldContain("start");
        File.Exists(journal.Pending).ShouldBeFalse();
    }
}
