using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the photo commands sign in with a declared API key and refuse a key whose owner is an administrator or is not the declared account, before any upload.</summary>
public sealed class ImmichCallerTests
{
    private const string Account = "photos@example.test";

    [Fact]
    public async Task An_import_signs_in_with_the_key_and_never_logs_in_as_the_administrator()
    {
        // Arrange
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);

        // Act
        var result = await ImmichImportFiles.Import(f, execute: true);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Logins.ShouldBe(0);
        f.Server.Requests.ShouldNotContain(static request => request.Path.StartsWith("auth/", StringComparison.Ordinal));
        f.Server.Requests.ShouldContain(static request => request.Path == "users/me" && request.Key == FakeImmich.ApiKey && request.Bearer == null);
        f.Server.Uploads.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task An_import_refuses_a_key_that_belongs_to_an_administrator_before_any_upload()
    {
        // Arrange
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.KeyOwnerIsAdmin = true;

        // Act
        var result = await ImmichImportFiles.Import(f, execute: true);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"Refused: Immich account '{Account}' is an administrator, but photo commands need only asset.upload and asset.statistics.", StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeImmich.ApiKey, StringComparison.Ordinal);
        f.Server.Uploads.ShouldBeEmpty();
        f.Server.Requests.ShouldNotContain(static request => request.Path.StartsWith("assets", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_import_refuses_a_key_that_belongs_to_another_account_than_the_declared_one()
    {
        // Arrange
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.KeyOwnerEmail = "someone.else@example.test";

        // Act
        var result = await ImmichImportFiles.Import(f, execute: true);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"Refused: the Immich API key belongs to account 'someone.else@example.test', but the declaration names '{Account}'.", StringComparison.Ordinal);
        f.Server.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_import_refuses_a_key_that_cannot_read_its_own_account_because_its_owner_cannot_be_checked()
    {
        // Arrange
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.KeyMayReadAccount = false;

        // Act
        var result = await ImmichImportFiles.Import(f, execute: true);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("so its owner cannot be checked. The key needs exactly asset.upload, asset.statistics and user.read", StringComparison.Ordinal);
        f.Server.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failing_account_lookup_is_an_unconfirmed_state_and_never_a_pass()
    {
        // Arrange
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.Fail("GET", "users/me", HttpStatusCode.InternalServerError);

        // Act
        var result = await ImmichImportFiles.Import(f, execute: true);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("(HTTP 500)", StringComparison.Ordinal);
        f.Server.Uploads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"email":"photos@example.test"}""")]
    [InlineData("""{"isAdmin":false}""")]
    [InlineData("""{"email":5,"isAdmin":false}""")]
    [InlineData("[]")]
    public async Task An_account_answer_without_the_owner_is_an_error_and_never_a_pass(string answer)
    {
        // Arrange
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.Replace("users/me", answer);

        // Act
        var result = await ImmichImportFiles.Import(f, execute: true);

        // Assert
        result.ExitCode.ShouldBe(2);
        f.Server.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_window_check_refuses_a_key_that_belongs_to_an_administrator()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var report = ImmichWindowFiles.Report(f.Root, "r.json", ImmichWindowFiles.Record(path, "id-a"));
        f.Server.KeyOwnerIsAdmin = true;

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"Refused: Immich account '{Account}' is an administrator", StringComparison.Ordinal);
        f.Server.Requests.ShouldNotContain(static request => request.Path.EndsWith("bulk-upload-check", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("  email: photos@example.test\n", "")]
    [InlineData("  apiKeyRef: IMMICH_KEY_REF\n", "")]
    [InlineData("  email: photos@example.test", "  email: not-an-address")]
    public async Task A_key_and_its_owner_are_declared_together_and_the_owner_is_an_address(string from, string to)
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.RunWith(ImmichFixture.Declaration.Replace(from, to, StringComparison.Ordinal), ["photos", "import", "--site", "{site}", "--source", f.Source], f.Stop.Token);

        // Assert
        result.ExitCode.ShouldBe(2);
        f.Server.Requests.ShouldBeEmpty();
    }
}
