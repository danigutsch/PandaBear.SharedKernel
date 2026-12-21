namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Checks that recovery can reclaim its own sensitive native state after a controller interruption.</summary>
public sealed class CaptureArtifactsTests
{
    [Fact]
    public async Task Removes_only_the_journaled_database_dump_and_labeled_helpers()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var operation = Guid.NewGuid().ToString("N");
        var helper = new string('a', 64);
        var runtime = new ScriptedDocker(root.Path, "CONTAINER ID\n" + helper, "", "");
        var site = runtime.Instance();
        var journal = new CaptureJournal(site, Path.Join(root.Path, "capture.age"), false, operation, "");

        // Act
        await new CaptureArtifacts(journal).Remove(TestContext.Current.CancellationToken);

        // Assert
        runtime.Requests[0].Arguments.ShouldContain("label=io.sharedkernel.recovery.capture=" + operation);
        runtime.Requests[1].Arguments[^1].ShouldBe(helper);
        runtime.Requests[2].Arguments[^1].ShouldBe("/tmp/service-backup-" + operation + ".dump");
    }

    [Fact]
    public async Task Rejects_an_unrecognized_native_helper_identity_before_removing_anything()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var runtime = new ScriptedDocker(root.Path, "unrelated name");
        var journal = new CaptureJournal(runtime.Instance(), Path.Join(root.Path, "capture.age"), false, Guid.NewGuid().ToString("N"), "");

        // Act
        Func<Task> cleanup = async () => await new CaptureArtifacts(journal).Remove(TestContext.Current.CancellationToken);

        // Assert
        await cleanup.ShouldThrow<RecoveryException>();
        runtime.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_controller_workspace_excludes_simultaneous_access_and_reclaims_plaintext()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var identity = Path.Join(root.Path, "synthetic.age");
        string path;

        // Act
        using (var first = PlaintextWorkspace.Open("test", identity))
        {
            path = first.DirectoryPath;
            File.WriteAllText(Path.Join(path, "sensitive-test"), "synthetic file");
            Action compete = () => PlaintextWorkspace.Open("test", identity).Dispose();

            compete.ShouldThrow<IOException>();
            File.Exists(Path.Join(path, "sensitive-test")).ShouldBeTrue();
        }

        // Assert
        Directory.Exists(path).ShouldBeFalse();
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Join(path, "interrupted"), "prior interrupted operation");
        using var second = PlaintextWorkspace.Open("test", identity);
        second.DirectoryPath.ShouldBe(path);
        File.Exists(Path.Join(path, "interrupted")).ShouldBeFalse();
    }
}
