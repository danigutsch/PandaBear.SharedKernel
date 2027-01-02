using System.Text;
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests how a local Forgejo gets its first account and a repository with files and issues.</summary>
public sealed class ForgejoSeedingTests
{
    [Fact]
    public async Task The_administrator_is_created_before_the_server_starts_with_the_password_only_in_the_environment()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var password = builder.AddParameter("owner-password", ForgejoSeedingRun.Password, secret: true);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));
        AllocatedEndpoints.Allocate(forgejo.Resource, "http", 4300);

        // Act
        forgejo.WithAdministrator("owner", password);
        var arguments = await AppHostModel.EvaluateArguments(forgejo.Resource, TestContext.Current.CancellationToken);
        var variables = await AppHostModel.EvaluateEnvironment(forgejo.Resource, builder.ExecutionContext, TestContext.Current.CancellationToken);

        // Assert
        arguments.Count.ShouldBe(3);
        arguments[0].ShouldBe("/bin/sh");
        arguments[1].ShouldBe("-c");
        var script = arguments[2].ShouldBeOfType<string>();
        script.ShouldContain("forgejo admin user create --admin", StringComparison.Ordinal);
        script.ShouldEndWith("exec forgejo web", StringComparison.Ordinal);
        script.ShouldNotContain(ForgejoSeedingRun.Password, StringComparison.Ordinal);
        variables["SHAREDKERNEL_ADMINISTRATOR_NAME"].ShouldBe("owner");
        variables["SHAREDKERNEL_ADMINISTRATOR_PASSWORD"].ShouldBeSameAs(password.Resource);
    }

    [Fact]
    public async Task A_publish_creates_no_account()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);

        // Act
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo")).WithAdministrator("owner");
        var arguments = await AppHostModel.EvaluateArguments(forgejo.Resource, TestContext.Current.CancellationToken);

        // Assert
        arguments.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("-owner")]
    [InlineData("own er")]
    [InlineData("owner:x")]
    public void An_account_name_that_could_change_the_command_or_the_sign_in_is_refused(string name)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        // Act
        Action configure = () => forgejo.WithAdministrator(name);

        // Assert
        configure.ShouldThrow<ArgumentException>().ParamName.ShouldBe("username");
    }

    [Fact]
    public void A_repository_needs_an_administrator_that_owns_it()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        // Act
        Action add = () => forgejo.AddRepository("sample", ".");

        // Assert
        add.ShouldThrow<InvalidOperationException>().Message.ShouldContain("WithAdministrator", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_repository_gets_the_files_in_one_commit_and_its_issues_from_their_authors()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(folder.Path, "src", "bin"));
        Directory.CreateDirectory(Path.Combine(folder.Path, ".git"));
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "src", "a.txt"), "content", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, ".hidden"), "kept", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "src", "bin", "built.txt"), "skipped", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, ".git", "HEAD"), "skipped", TestContext.Current.CancellationToken);
        using var server = new FakeForgejo();
        await using var run = ForgejoSeedingRun.Create(server, folder.Path,
            new ForgejoSeedIssue("Ready", "Body") { Labels = ["agent: ready"] }, new ForgejoSeedIssue("Outside", "Body") { Author = "stranger" });

        // Act
        await run.Seed();

        // Assert
        run.State().ShouldBe(KnownResourceStates.Running);
        server.Requests.ToArray().ShouldBe([
            "GET /repos/owner/sample", "POST /user/repos", "GET /repos/owner/sample/labels", "GET /repos/owner/sample/issues",
            "POST /repos/owner/sample/issues as owner", "POST /repos/owner/sample/labels", "PUT /repos/owner/sample/issues/1/labels",
            "GET /users/stranger", "POST /admin/users", "POST /repos/owner/sample/issues as stranger",
            "POST /repos/owner/sample/contents", "DELETE /users/owner/tokens/aspire-sample", "POST /users/owner/tokens"]);
        using var commit = JsonDocument.Parse(server.Bodies["POST /repos/owner/sample/contents"]);
        var files = commit.RootElement.GetProperty("files").EnumerateArray().ToDictionary(
            file => file.GetProperty("path").GetString()!, file => Encoding.UTF8.GetString(file.GetProperty("content").GetBytesFromBase64()), StringComparer.Ordinal);
        files.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe([".hidden", "src/a.txt"]);
        files["src/a.txt"].ShouldBe("content");
    }

    [Fact]
    public async Task A_kept_repository_is_left_alone()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo { RepositoryExists = true, RepositoryIsEmpty = false };
        await using var run = ForgejoSeedingRun.Create(server, folder.Path, new ForgejoSeedIssue("Ready", "Body"));

        // Act
        await run.Seed();

        // Assert
        run.State().ShouldBe(KnownResourceStates.Running);
        server.Requests.ShouldNotContain(request => request.StartsWith("POST /repos", StringComparison.Ordinal) || request == "POST /user/repos");
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task A_server_restart_keeps_the_token_that_resources_already_hold_while_it_works(bool accepted, int issued)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo { RepositoryExists = true, RepositoryIsEmpty = false, AcceptsTokens = accepted };
        await using var run = ForgejoSeedingRun.Create(server, folder.Path);

        // Act
        await run.Seed();
        await run.Seed();

        // Assert
        server.Requests.Count(request => request == "POST /users/owner/tokens").ShouldBe(issued);
    }

    [Fact]
    public async Task A_reference_holds_the_address_the_repository_and_the_token()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo();
        await using var run = ForgejoSeedingRun.Create(server, folder.Path);

        // Act
        await run.Seed();
        var connection = await run.Repository.ConnectionStringExpression.GetValueAsync(TestContext.Current.CancellationToken);

        // Assert
        connection.ShouldBe($"Endpoint=http://localhost:4300;Repository=owner/sample;Token={FakeForgejo.Token}");
    }

    [Theory]
    [InlineData("POST /users/owner/tokens")]
    [InlineData("POST /repos/owner/sample/contents")]
    [InlineData("POST /repos/owner/sample/issues as owner")]
    public async Task A_refused_request_is_reported_with_its_status_and_without_secrets(string request)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo { FailingRequest = request };
        await using var run = ForgejoSeedingRun.Create(server, folder.Path, new ForgejoSeedIssue("Ready", "Body"));

        // Act
        await run.Seed();
        var log = await run.Log();

        // Assert
        run.State().ShouldBe(KnownResourceStates.FailedToStart);
        log.ShouldContain("500", StringComparison.Ordinal);
        log.ShouldNotContain("-secret", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("POST /repos/owner/sample/issues as owner")]
    [InlineData("PUT /repos/owner/sample/issues/1/labels")]
    [InlineData("POST /repos/owner/sample/contents")]
    [InlineData("POST /users/owner/tokens")]
    public async Task A_server_restart_finishes_what_a_failure_left_undone_without_repeating_the_rest(string request)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo { FailingRequest = request };
        await using var run = ForgejoSeedingRun.Create(server, folder.Path, new ForgejoSeedIssue("Ready", "Body") { Labels = ["agent: ready"] });
        await run.Seed();
        server.FailingRequest = null;
        server.Requests.Clear();

        // Act
        await run.Seed();

        // Assert
        run.State().ShouldBe(KnownResourceStates.Running);
        server.Issues.ToArray().ShouldBe(["Ready"]);
        server.Labels.ToArray().ShouldBe(["agent: ready"]);
        server.RepositoryIsEmpty.ShouldBeFalse();
        server.Requests[^1].ShouldBe("POST /users/owner/tokens");
    }

    [Fact]
    public async Task Seeds_that_overlap_run_one_after_the_other()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo();
        await using var run = ForgejoSeedingRun.Create(server, folder.Path, new ForgejoSeedIssue("Outside", "Body") { Author = "stranger" });

        // Act
        await Task.WhenAll(run.Seed(), run.Seed());

        // Assert
        server.MostRequestsAtOnce.ShouldBe(1);
        server.Issues.ToArray().ShouldBe(["Outside"]);
    }

    [Fact]
    public void A_missing_source_folder_is_refused_when_the_repository_is_added()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo")).WithAdministrator("owner");

        // Act
        Action add = () => forgejo.AddRepository("sample", "no-such-folder");

        // Assert
        add.ShouldThrow<DirectoryNotFoundException>().Message.ShouldContain("no-such-folder", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_publish_that_needs_the_token_fails_instead_of_waiting()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo")).WithAdministrator("owner");
        var repository = forgejo.AddRepository("sample", folder.Path).Resource;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        // Act
        var localRunException = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await repository.Token.GetValueAsync(timeout.Token));

        // Assert
        localRunException.Message.ShouldContain("local run", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("POST /repos/owner/sample/contents")]
    [InlineData("POST /users/owner/tokens")]
    public async Task A_resource_that_needs_the_token_fails_instead_of_waiting_when_seeding_failed(string request)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo { FailingRequest = request };
        await using var run = ForgejoSeedingRun.Create(server, folder.Path);

        // Act
        await run.Seed();

        // Assert
        var sampleException = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await run.Repository.ConnectionStringExpression.GetValueAsync(TestContext.Current.CancellationToken));
        sampleException.Message.ShouldContain("sample", StringComparison.Ordinal);
    }
}
