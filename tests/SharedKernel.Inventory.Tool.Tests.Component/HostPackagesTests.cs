using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the CLI's read-only Docker runtime plan and its versioned offline lock boundary.</summary>
public sealed class HostPackagesTests
{
    [Fact]
    public async Task Plan_queries_the_guest_and_returns_only_missing_runtime_packages()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, "docker.io\t29.1.3\tii \n"));

        // Act
        var result = await HostPackages.Plan(observer, TestContext.Current.CancellationToken);

        // Assert
        var changes = result.ShouldBeSuccess();
        changes.Select(static c => c.Requirement.Name.Value).ShouldBe(["docker-compose-v2"]);
        observer.Runs.ShouldHaveSingleItem().FileName.ShouldBe("/usr/bin/dpkg-query");
    }

    [Theory]
    [InlineData("lock.json", null)]
    [InlineData(null, "/var/tmp/stage")]
    public async Task Offline_options_must_be_supplied_together(string? lockFile, string? guestDirectory)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var result = await HostPackages.Apply(runner, runner, lockFile, guestDirectory, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("missing")]
    [InlineData("not-sha256")]
    [InlineData("source-escape")]
    [InlineData("bad-hex")]
    [InlineData("empty-archive")]
    [InlineData("wrong-architecture")]
    [InlineData("duplicate-package")]
    [InlineData("wrong-platform")]
    [InlineData("wrong-roots")]
    public async Task Invalid_locks_cannot_reach_the_guest(string problem)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "runtime.lock.json");
        var content = problem switch
        {
            "unknown" => Lock.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"extra\":true", StringComparison.Ordinal),
            "duplicate" => Lock.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1", StringComparison.Ordinal),
            "missing" => Lock.Replace("\"suite\":\"noble\",", "", StringComparison.Ordinal),
            "not-sha256" => Lock.Replace("sha256:", "sha512:", StringComparison.Ordinal),
            "source-escape" => Lock.Replace("engine.deb", "../engine.deb", StringComparison.Ordinal),
            "bad-hex" => Lock.Replace("sha256:aa", "sha256:zz", StringComparison.Ordinal),
            "empty-archive" => Lock[..Lock.IndexOf("{\"fileName\"", StringComparison.Ordinal)] + "]}",
            "wrong-architecture" => Lock.Replace("\"version\":\"1.2\",\"architecture\":\"amd64\"", "\"version\":\"1.2\",\"architecture\":\"arm64\"", StringComparison.Ordinal),
            "duplicate-package" => Lock.Replace("\"name\":\"docker.io\"", "\"name\":\"docker-compose-v2\"", StringComparison.Ordinal),
            "wrong-platform" => Lock.Replace("ubuntu", "other", StringComparison.Ordinal),
            _ => Lock.Replace("[\"docker.io\",\"docker-compose-v2\"]", "[\"docker.io\",\"other\"]", StringComparison.Ordinal),
        };
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var result = await HostPackages.Apply(runner, runner, path, "/var/tmp/stage", TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("jammy", "amd64", false)]
    [InlineData("noble", "arm64", false)]
    [InlineData("noble", "amd64", true)]
    public async Task A_reviewed_bundle_matches_the_actual_guest_before_privileged_execution(string suite, string architecture, bool expected)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "runtime.lock.json");
        await File.WriteAllTextAsync(path, Lock, TestContext.Current.CancellationToken);
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, $"ID=ubuntu\nVERSION_CODENAME=\"{suite}\"\n"),
            new ProcessOutput(0, architecture + "\n"), new ProcessOutput(0, "docker.io\t1.2\tii \ndocker-compose-v2\t1.3\tii \n"));
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(1, ""));

        // Act
        var result = await HostPackages.Apply(observer, elevated, path, "/var/tmp/stage", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(expected);
        elevated.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Omitting_the_bundle_uses_native_repositories_for_missing_packages()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(100, ""));

        // Act
        var result = await HostPackages.Apply(observer, elevated, null, null, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldHaveSingleItem().Arguments.ShouldContain("update");
    }

    [Fact]
    public async Task A_failed_target_observation_never_reaches_privileged_execution()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "runtime.lock.json");
        await File.WriteAllTextAsync(path, Lock, TestContext.Current.CancellationToken);
        var observer = ScriptedProcessRunner.Throwing(new TimeoutException());
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var result = await HostPackages.Apply(observer, elevated, path, "/var/tmp/stage", TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldBeEmpty();
    }

    private const string Lock = """
        {"schemaVersion":1,"distribution":"ubuntu","suite":"noble","architecture":"amd64","packages":["docker.io","docker-compose-v2"],"archives":[
        {"fileName":"engine.deb","name":"docker.io","version":"1.2","architecture":"amd64","checksum":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},
        {"fileName":"compose.deb","name":"docker-compose-v2","version":"1.3","architecture":"amd64","checksum":"sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}]}
        """;
}
