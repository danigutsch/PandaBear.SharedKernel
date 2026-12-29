using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests the token file and the status code that a refusal carries.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenFileTests
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    [UnixFact]
    public void Write_creates_an_owner_only_file_that_reads_back()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "token");

        // Act
        TokenFile.Write(path, "ghs_one");

        // Assert
        File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        File.ReadAllText(path).ShouldBe("ghs_one\n");
        TokenFile.Read(path).ShouldBe("ghs_one");
        Directory.GetFileSystemEntries(root.Path).ShouldHaveSingleItem();
    }

    [UnixFact]
    public void Write_replaces_an_existing_file_by_rename_and_narrows_its_mode()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "token");
        File.WriteAllText(path, "ghs_old\n");
        File.SetUnixFileMode(path, OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        using var before = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        // Act
        TokenFile.Write(path, "ghs_new");

        // Assert
        before.ReadToEnd().ShouldBe("ghs_old\n");
        File.ReadAllText(path).ShouldBe("ghs_new\n");
        File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        Directory.GetFileSystemEntries(root.Path).ShouldHaveSingleItem();
    }

    [UnixFact]
    public void Read_trims_the_white_space_around_the_token()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "token");
        File.WriteAllText(path, "  ghs_one \r\n\n");
        File.SetUnixFileMode(path, OwnerOnly);

        // Act
        var token = TokenFile.Read(path);

        // Assert
        token.ShouldBe("ghs_one");
    }

    [UnixTheory]
    [InlineData("ghs_one\n", 0b110_100_000, "wider than 0600")]
    [InlineData("ghs_one\n", 0b110_000_100, "wider than 0600")]
    [InlineData("ghs_one\n", 0b000_000_000, "cannot be read")]
    [InlineData("", 0b110_000_000, "does not hold one token")]
    [InlineData(" \n\t\n", 0b110_000_000, "does not hold one token")]
    [InlineData("ghs_one ghs_two\n", 0b110_000_000, "does not hold one token")]
    [InlineData("ghs_one\nghs_two\n", 0b110_000_000, "does not hold one token")]
    public void Read_refuses_a_file_that_is_shared_unreadable_or_not_one_token(string content, int mode, string expected)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "token");
        File.WriteAllText(path, content);
        File.SetUnixFileMode(path, (UnixFileMode)mode);

        // Act
        Action read = () => TokenFile.Read(path);
        var exception = read.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghs_", StringComparison.Ordinal);
    }

    [UnixFact]
    public void Read_refuses_a_missing_file_and_a_file_that_is_too_large()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var large = Path.Combine(root.Path, "large");
        File.WriteAllText(large, new string('a', 4097));
        File.SetUnixFileMode(large, OwnerOnly);

        // Act
        Action readMissing = () => TokenFile.Read(Path.Combine(root.Path, "missing"));
        Action readLarge = () => TokenFile.Read(large);
        var missing = readMissing.ShouldThrow<GitHubAppException>();
        var tooLarge = readLarge.ShouldThrow<GitHubAppException>();

        // Assert
        missing.Message.ShouldContain("does not exist", StringComparison.Ordinal);
        tooLarge.Message.ShouldContain("larger than 4096 bytes", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_carries_its_status_code_through_a_failed_publication()
    {
        // Arrange
        var github = new FakeGitHub { Refusal = HttpStatusCode.Forbidden };
        using var client = github.CreateClient();
        var publisher = new BranchPublisher(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "feature/x"));

        // Act
        Func<Task> publish = async () => await publisher.Publish(FakeGitHub.BaseOid, [], static (_, _) => Task.FromResult(Array.Empty<byte>()), TestContext.Current.CancellationToken);
        var refused = await publish.ShouldThrow<GitHubAppException>();
        var wrapped = new PublishFailedException("failed", [], refused);

        // Assert
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        wrapped.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        new GitHubAppException("other").StatusCode.ShouldBeNull();
    }
}
