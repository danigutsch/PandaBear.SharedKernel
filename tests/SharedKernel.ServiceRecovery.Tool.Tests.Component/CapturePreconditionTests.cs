using SharedKernel.Secrets.Age;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Exercises the source writer safeguards before any archive encryption or database mutation.</summary>
public sealed class CapturePreconditionTests
{
    [Theory]
    [InlineData("false", "t", "f")]
    [InlineData("true", "f", "f")]
    [InlineData("true", "t", "t")]
    public async Task Refuses_a_stopped_writer_inaccessible_database_or_permanent_fence(string running, string connections, string fenced)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, "f", running, connections, "t", fenced);
        var instance = scenario.Instance();
        var output = Path.Join(root.Path, "untouched.age");
        var tools = new ProcessAgeTool(scenario, Path.Join(root.Path, "age"), Path.Join(root.Path, "age-keygen"));

        Func<Task> capture = async () => await RecoveryCapture.Capture(instance, tools, output, "unresolved", false, TestContext.Current.CancellationToken);

        // Act
        var refusal = await capture.ShouldThrow<RecoveryException>();

        // Assert
        refusal.Message.ShouldContain("original running writer", StringComparison.Ordinal);
        File.Exists(output).ShouldBeFalse();
        scenario.Requests.Any(request => request.Arguments.Contains("stop")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("relative")]
    [InlineData("directory")]
    [InlineData("existing-file")]
    public async Task Existing_or_relative_destinations_never_receive_an_archive(string shape)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, "f");
        var instance = scenario.Instance();
        var path = shape switch { "relative" => "relative.age", "directory" => root.Path, _ => Path.Join(root.Path, "preserved.age") };
        var ct = TestContext.Current.CancellationToken;
        if (shape == "existing-file")
        {
            await File.WriteAllTextAsync(path, "retained", ct);
        }

        var tools = new ProcessAgeTool(scenario, Path.Join(root.Path, "age"), Path.Join(root.Path, "age-keygen"));

        // Act
        Func<Task> capture = async () => await RecoveryCapture.Capture(instance, tools, path, "", false, ct);

        // Assert
        await capture.ShouldThrow<IOException>();
        if (shape == "existing-file")
        {
            var content = await File.ReadAllTextAsync(path, ct);
            content.ShouldBe("retained");
        }
    }

    [Fact]
    public async Task A_sealed_interrupted_final_capture_refuses_a_restarted_original_writer()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, "true");
        var instance = scenario.Instance();
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Join(root.Path, "published.age");
        await File.WriteAllTextAsync(path, "sealed archive", ct);
        var journal = new CaptureJournal(instance, path, true, Guid.NewGuid().ToString("N"), await RecoveryFence.Digest(path, ct));

        Func<Task> publish = async () => await journal.Publish(ct);

        // Act
        var refusal = await publish.ShouldThrow<RecoveryException>();

        // Assert
        refusal.Message.ShouldContain("resumed", StringComparison.Ordinal);
        scenario.Requests.ShouldHaveSingleItem();
    }
}
