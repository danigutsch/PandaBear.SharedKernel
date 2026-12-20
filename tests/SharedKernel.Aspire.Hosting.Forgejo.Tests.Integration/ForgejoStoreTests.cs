using System.Data.Common;
using System.Net.Http.Headers;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.Repositories;
using SharedKernel.Repositories.Forgejo;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Checks the issue and pull request stores against a real server, where the fakes of the unit tests could be wrong.</summary>
public sealed class ForgejoStoreTests
{
    [Fact]
    public async Task Issues_and_pull_requests_are_read_and_written_as_the_contracts_say()
    {
        // Arrange
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = timeout.Token;
        using var server = new SelfSignedServer();
        var source = Directory.CreateDirectory(Path.Combine(server.WorkingDirectory, "source"));
        await File.WriteAllTextAsync(Path.Combine(source.FullName, "README.md"), "sample", ct);
        await using var runtime = new ForgejoRuntime();
        var stack = new SeededForgejo(server, source.FullName, $"test-forgejo-stores-{Guid.NewGuid():N}");
        await runtime.CreateVolumes(ct, [.. stack.Volumes]);
        await using var application = await stack.Start("first-Password-1", ct);
        var settings = new DbConnectionStringBuilder { ConnectionString = await application.GetConnectionString("sample", ct) };
        var (address, repository, token) = (new Uri((string)settings["Endpoint"]), (string)settings["Repository"], (string)settings["Token"]);
        using var connection = new ForgejoConnection(server.CreateHandler(), address, repository, new ProductInfoHeaderValue("sharedkernel-test", "1.0"), token);
        var issues = new ForgejoIssueStore(connection);
        var pullRequests = new ForgejoPullRequestStore(connection);
        await new GitClient(server.AuthorityPath, "example-owner", token)
            .PushNewBranch(server.WorkingDirectory, new Uri(address, repository + ".git"), "agent/1", ct);

        // Act
        var listed = await issues.ListOpen("agent: ready", ct);
        var ready = listed.ShouldHaveSingleItem();
        var unknown = await issues.ListOpen("no such label", ct);
        Func<Task> addUnknown = async () => await issues.AddLabel(ready.Number, "no such label", ct);
        await addUnknown.ShouldThrow<InvalidOperationException>();
        await issues.Comment(ready.Number, "Working on it.", ct);
        await issues.RemoveLabel(ready.Number, "agent: ready", ct);
        await issues.RemoveLabel(ready.Number, "agent: ready", ct);
        await issues.RemoveLabel(ready.Number, "no such label", ct);
        var unlabelled = await issues.Find(ready.Number, ct);
        await issues.AddLabel(ready.Number, "agent: ready", ct);
        var before = await pullRequests.FindOpen("agent/1", ct);
        var created = await pullRequests.CreateDraft(new RepositoryPullRequestDraft("Add a guide", "Closes the issue.", "agent/1", "main"), ct);
        var found = await pullRequests.FindOpen("agent/1", ct);
        var asIssue = await issues.Find(created.Number, ct);

        // Assert
        ready.Title.ShouldBe("Ready");
        ready.Author.ShouldBe("example-owner");
        ready.IsOpen.ShouldBeTrue();
        unknown.ShouldBeEmpty();
        unlabelled.ShouldNotBeNull().Labels.ShouldBeEmpty();
        before.ShouldBeNull();
        created.ShouldBe(new RepositoryPullRequest(created.Number, "WIP: Add a guide", "agent/1", "main", true, created.Address));
        found.ShouldBe(created);
        asIssue.ShouldBeNull();
    }
}
