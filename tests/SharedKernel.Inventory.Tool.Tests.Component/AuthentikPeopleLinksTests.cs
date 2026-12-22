using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that links are minted on demand for named declared people only, and are never printed.</summary>
public sealed class AuthentikPeopleLinksTests
{
    [Fact]
    public async Task Links_are_minted_for_the_named_people_into_an_owner_only_file_and_never_printed()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        var path = f.PathOf("links.txt");

        // Act
        var result = await f.Run("links", extra: ["--person", "bob", "--person", "alice", "--person", "bob", "--links-file", path]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK minted 2 set-password link(s)", StringComparison.Ordinal);
        var card = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        card.ShouldContain("=== alice ===", StringComparison.Ordinal);
        card.ShouldContain("=== bob ===", StringComparison.Ordinal);
        f.Server.Requests.Count(static r => r.Path.EndsWith("/recovery/", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task A_person_who_is_not_declared_is_refused_without_a_request_that_mints()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("links", extra: ["--person", "root", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("REFUSED not declared: root", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declared_person_without_an_account_is_refused()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("links", extra: ["--person", "alice", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("declared but not in Authentik, run apply first: alice", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task A_missing_recovery_flow_fails_the_command(HttpStatusCode status)
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.MintStatus = status;

        // Act
        var result = await f.Run("links", extra: ["--person", "alice", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("does the active brand have a recovery flow?", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_links_file_that_cannot_be_written_fails_the_command()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("links", extra: ["--person", "alice", "--links-file", f.PathOf("missing-directory/links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_link_that_cannot_be_minted_is_a_failure_on_standard_error()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.MintStatus = HttpStatusCode.NotFound;

        // Act
        var result = await f.RunStreams("links", extra: ["--person", "alice", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL alice: no set-password link, Authentik would not mint one (does the active brand have a recovery flow?)\n");
        result.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_links_file_that_cannot_be_written_is_a_failure_on_standard_error()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.RunStreams("links", extra: ["--person", "alice", "--links-file", f.PathOf("missing-directory/links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL the links file could not be written; the minted links were discarded\n");
        result.Output.ShouldBeEmpty();
    }
}
