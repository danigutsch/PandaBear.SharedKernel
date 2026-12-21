using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that restore verification logs in, counts drives and compares declared files, fails on a restore that is merely reachable, and only reads.</summary>
public sealed class OpenCloudRestoreTests
{
    [Fact]
    public async Task A_populated_instance_passes_and_the_check_only_reads()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("ok: admin authenticated, 2 drive(s) served, 1 declared file(s) verified", StringComparison.Ordinal);
        fixture.Server.Requests.Select(request => request.Method).Distinct().ShouldBe(["GET"]);
        fixture.Server.Requests.Select(request => request.Target).ShouldBe(["/graph/v1.0/me?%24expand=appRoleAssignments", "/graph/v1.0/drives", "/remote.php/webdav/Documents/sentinel.txt"]);
        fixture.Server.Requests.All(request => request.Account == "admin").ShouldBeTrue();
    }

    [Fact]
    public async Task A_declaration_without_files_checks_the_login_and_the_drives_alone()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        // Act
        var result = await fixture.Verify("version: 1\nserver: https://scratch.example.test/\nappTokenFile: " + fixture.TokenFile + "\naccount: admin\n");

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("0 declared file(s) verified", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reachable_but_empty_instance_fails_because_the_declared_file_is_gone()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Files.Clear();

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("answered 404", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_file_fails_with_its_name()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Files["Documents/sentinel.txt"] = OpenCloudRestoreFixture.Bytes("tampered");

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("Documents/sentinel.txt", StringComparison.Ordinal);
        result.Error.ShouldContain("declared content", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_failing_file_is_reported_not_only_the_first()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Files["Documents/other.txt"] = OpenCloudRestoreFixture.Bytes("other");
        fixture.Server.Files.Remove("Documents/sentinel.txt");

        // Act
        var result = await fixture.Verify(fixture.Declaration(files: $"  - path: Documents/sentinel.txt\n    sha256: {new string('a', 64)}\n  - path: Documents/other.txt\n    sha256: {new string('b', 64)}"));

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(2);
    }

    [Fact]
    public async Task A_file_larger_than_the_limit_fails_without_being_hashed()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Files["Documents/sentinel.txt"] = new byte[OpenCloudGraph.MaxFile + 1];

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("larger than", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_with_spaces_and_non_ascii_characters_is_requested_encoded()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var content = OpenCloudRestoreFixture.Bytes("encoded");
        fixture.Server.Files["My Files/été.txt"] = content;

        // Act
        var result = await fixture.Verify(fixture.Declaration(files: $"  - path: \"My Files/été.txt\"\n    sha256: {OpenCloudRestoreFixture.Digest(content)}"));

        // Assert
        result.ShouldSucceed();
        fixture.Server.Requests[^1].Target.ShouldContain("My%20Files", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fewer_drives_than_declared_means_the_storage_half_did_not_come_back()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Drives = 0;

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("listed 0 drive(s)", StringComparison.Ordinal);
        result.Error.ShouldContain("storage half", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_minimum_of_drives_is_enforced()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        // Act
        var result = await fixture.Verify(fixture.Declaration(drives: "minimumDrives: 3"));

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("fewer than the 3 declared", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exactly_the_declared_minimum_of_drives_passes()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Drives = 3;

        // Act
        var result = await fixture.Verify(fixture.Declaration(drives: "minimumDrives: 3"));

        // Assert
        result.ShouldSucceed();
    }

    [Fact]
    public async Task The_administrator_role_is_refused_even_next_to_an_ordinary_role()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.OtherRoleIds.Add("d7beeea8-8ff4-406b-8fb6-ab2dd81e6b11");
        fixture.Server.RoleId = "71881883-1768-46bd-a24d-a356a2afdf7f";

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("holds the administrator role", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_login_that_is_refused_means_the_token_and_the_identity_store_disagree()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("stale.token", "stale-token\n");

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: path));

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("answered 401", StringComparison.Ordinal);
        result.Error.ShouldContain("do not describe the same install", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_account_with_the_administrator_role_is_refused_before_anything_else_is_read()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.RoleId = "71881883-1768-46bd-a24d-a356a2afdf7f";

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Refused: OpenCloud account 'admin' holds the administrator role", StringComparison.Ordinal);
        result.Error.ShouldContain("Nothing was read.", StringComparison.Ordinal);
        fixture.Server.Requests.Select(request => request.Target).ShouldBe(["/graph/v1.0/me?%24expand=appRoleAssignments"]);
    }

    [Fact]
    public async Task An_answer_without_role_assignments_is_a_failure_and_never_a_pass()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.OmitRoles = true;

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("did not report the role of admin", StringComparison.Ordinal);
        fixture.Server.Requests.Select(request => request.Target).ShouldBe(["/graph/v1.0/me?%24expand=appRoleAssignments"]);
    }

    [Fact]
    public async Task A_login_that_names_another_account_fails()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.ReportedName = "mallory";

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("was named 'mallory'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_drive_listing_that_is_refused_to_an_account_that_just_logged_in_fails()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Overrides["GET /graph/v1.0/drives"] = (HttpStatusCode.Forbidden, "");

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("answered 403", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"value":"no list"}""")]
    public async Task A_drive_listing_of_the_wrong_shape_fails(string body)
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Overrides["GET /graph/v1.0/drives"] = (HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("drives", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_is_an_answer_that_is_not_followed()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Overrides["GET /graph/v1.0/me"] = (HttpStatusCode.Found, "");

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("answered 302", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_instance_that_does_not_answer_proves_nothing()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Faults.Add("GET /graph/v1.0/me");

        // Act
        var result = await fixture.Verify(fixture.Declaration());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("nothing was proven", StringComparison.Ordinal);
        result.Error.ShouldNotContain("private transport failure", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_timeout_that_is_not_positive_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        // Act
        var result = await fixture.Verify(fixture.Declaration(), "--timeout", "0");

        // Assert
        result.ExitCode.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
