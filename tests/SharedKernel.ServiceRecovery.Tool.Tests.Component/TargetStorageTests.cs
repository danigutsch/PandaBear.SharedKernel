namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Checks that native storage recovery mutates only the identified transaction and empty target directories.</summary>
public sealed class TargetStorageTests
{
    [Fact]
    public async Task Refuses_ambiguous_transaction_helpers_before_starting_any_container()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var runtime = new ScriptedDocker(root.Path, "CONTAINER ID\n" + new string('a', 64) + "\n" + new string('b', 64));
        var site = runtime.Instance();

        // Act
        Func<Task> open = async () => await TargetStorage.Open(site, "synthetic-run", TestContext.Current.CancellationToken);

        // Assert
        await open.ShouldThrow<RecoveryException>();
        runtime.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("occupied")]
    [InlineData("")]
    public async Task Rejects_existing_or_unobserved_repository_contents_before_extracting_anything(string contents)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var runtime = new ScriptedDocker(root.Path, "", contents);
        var storage = new TargetStorage(runtime.Instance(), "helper", "/site/.stage");

        // Act
        Func<Task> prepare = async () => await storage.Prepare(root.Path, "run", TestContext.Current.CancellationToken);

        // Assert
        await prepare.ShouldThrow<RecoveryException>();
        runtime.Requests.Count.ShouldBe(2);
        runtime.Requests.Any(request => request.Arguments.Contains("cp")).ShouldBeFalse();
    }

    [Fact]
    public async Task Rejects_a_mount_that_became_occupied_immediately_before_the_swap()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var runtime = new ScriptedDocker(root.Path, "occupied");
        var storage = new TargetStorage(runtime.Instance(), "helper", "/site/.stage");

        // Act
        Func<Task> install = async () => await storage.Install(TestContext.Current.CancellationToken);

        // Assert
        await install.ShouldThrow<RecoveryException>();
        runtime.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recovers_only_owned_directory_renames_in_reverse_order(bool owns)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var operation = Guid.NewGuid().ToString("N");
        var helper = new string('d', 64);
        string[] results = owns
            ? ["CONTAINER ID\n" + helper, "", operation, "", "", "true", "", ""]
            : ["CONTAINER ID\n" + helper, "", "absent", ""];
        var runtime = new ScriptedDocker(root.Path, results);
        var storage = await TargetStorage.Open(runtime.Instance(), operation, ct);

        await storage.Rollback(ct);

        // Act
        await storage.Cleanup();

        // Assert
        runtime.Requests[^1].Arguments[^1].ShouldBe(helper);
        if (owns)
        {
            runtime.Requests[3].Arguments[^1].ShouldBe("config");
            runtime.Requests[4].Arguments[^1].ShouldBe("data");
            runtime.Requests[^2].Arguments[^1].ShouldBe("/site/.service-recovery-" + operation);
        }
        else
        {
            runtime.Requests.Count.ShouldBe(4);
        }
    }
}
