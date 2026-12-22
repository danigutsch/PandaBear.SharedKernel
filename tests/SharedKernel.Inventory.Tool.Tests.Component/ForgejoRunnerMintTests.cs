namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that minting writes the token only to an owner-only file, replaces the earlier row of the same name and cleans up after a user mint.</summary>
public sealed class ForgejoRunnerMintTests
{
    [Fact]
    public async Task An_organization_mint_writes_the_token_to_an_owner_only_file_and_prints_only_the_uuid()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        var file = Path.Join(dir.Path, "token");

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", file);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var row = f.Forge.Runners.Named("org:acme", "ci").ShouldHaveSingleItem();
        result.Output.ShouldContain($"OK acme/ci: registered as {row["uuid"]}", StringComparison.Ordinal);
        var written = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        written.ShouldBe(row["token"]!.GetValue<string>());
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task A_second_mint_deletes_the_earlier_row_of_that_name_and_only_that_row()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        var first = f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        var other = f.Forge.Runners.AddRunner("org:acme", "build", "idle", "docker");
        f.Forge.Runners.AddRunner("org:other", "ci", "idle", "docker");

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Deleted the earlier registration of acme/ci", StringComparison.Ordinal);
        var kept = f.Forge.Runners.Named("org:acme", "ci").ShouldHaveSingleItem();
        kept["id"]!.GetValue<long>().ShouldBeGreaterThan(first["id"]!.GetValue<long>());
        f.Forge.Runners.Named("org:acme", "build").ShouldHaveSingleItem()["id"]!.GetValue<long>().ShouldBe(other["id"]!.GetValue<long>());
        f.Forge.Runners.Named("org:other", "ci").ShouldHaveSingleItem();
        f.Forge.Runners.LiveTokens.ShouldNotContain("registration-token-" + first["id"]);
    }

    [Fact]
    public async Task A_user_mint_registers_with_a_temporary_token_that_is_deleted_again_and_never_printed()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "dave", "personal", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Forge.Runners.Named("user:dave", "personal").ShouldHaveSingleItem();
        f.Forge.Runners.TemporaryTokens.ShouldBe(0);
        var secret = f.Forge.Runners.IssuedSecrets.ShouldHaveSingleItem();
        f.Forge.Requests.Where(request => request.Path.Contains("admin/users/dave/tokens", StringComparison.Ordinal)).Select(static request => request.Method).ShouldBe(["POST", "DELETE"]);
        f.Forge.Requests.Where(request => request.Path.StartsWith("/api/v1/user/actions/runners", StringComparison.Ordinal) && request.Authorization != "token " + secret).ShouldBeEmpty();
        f.Forge.Requests.Where(request => request.Body is not null && request.Body.Contains("write:user", StringComparison.Ordinal)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_user_mint_that_fails_still_deletes_the_temporary_token()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.Fail("POST", "/user/actions/runners", System.Net.HttpStatusCode.InternalServerError);

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "dave", "personal", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2, result.Output);
        f.Forge.Runners.TemporaryTokens.ShouldBe(0);
        File.Exists(Path.Join(dir.Path, "token")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_temporary_token_that_cannot_be_deleted_fails_the_mint_by_name()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.Fail("DELETE", "/admin/users/dave/tokens", System.Net.HttpStatusCode.InternalServerError);

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "dave", "personal", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("The temporary token runner-register of user dave was not deleted", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_registration_without_a_token_fails_and_says_the_earlier_row_is_already_gone()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.Runners.OmitToken = true;
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("returned no uuid and token. Any earlier registration of that name was already deleted", StringComparison.Ordinal);
        File.Exists(Path.Join(dir.Path, "token")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_token_that_cannot_be_written_is_reported_as_lost_without_printing_it()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        var file = Path.Join(dir.Path, "token");
        f.Forge.Runners.OnRegister = () => File.WriteAllText(file, "someone else's file");

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", file);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("the token could not be written to the output file and is lost", StringComparison.Ordinal);
        var kept = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        kept.ShouldBe("someone else's file");
    }

    [Fact]
    public async Task Minting_on_the_runner_host_or_inside_a_ci_job_is_refused_before_any_request()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.HostName = "Runner-Host.lan";
        var onHost = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "a"));
        onHost.ShouldNotLeakSecrets();
        f.HostName = "operator-laptop";
        f.Environment["GITEA_ACTIONS"] = "true";

        // Act
        var inCi = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "b"));

        // Assert
        inCi.ShouldNotLeakSecrets();
        onHost.ExitCode.ShouldBe(2);
        onHost.Output.ShouldContain("REFUSING: this host is Runner-Host", StringComparison.Ordinal);
        inCi.ExitCode.ShouldBe(2);
        inCi.Output.ShouldContain("REFUSING: GITEA_ACTIONS is set, so this is a CI job", StringComparison.Ordinal);
        f.Forge.Requests.Where(static r => r.Path != "/api/v1/user").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("existing")]
    [InlineData("missing-directory")]
    public async Task An_output_that_exists_or_has_no_directory_is_refused_before_any_request(string flaw)
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        var file = flaw == "existing" ? Path.Join(dir.Path, "token") : Path.Join(dir.Path, "nowhere", "token");
        if (flaw == "existing")
        {
            await File.WriteAllTextAsync(file, "keep", TestContext.Current.CancellationToken);
        }

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", file);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("an existing file is never replaced", StringComparison.Ordinal);
        f.Forge.Requests.Where(static r => r.Path != "/api/v1/user").ShouldBeEmpty();
        if (flaw == "existing")
        {
            var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            content.ShouldBe("keep");
        }
    }

    [Fact]
    public async Task A_registration_that_is_not_declared_or_a_declaration_without_runners_is_refused()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();

        var unknown = await ForgejoRunnerSteps.Mint(f, "acme", "other", Path.Join(dir.Path, "token"));
        unknown.ShouldNotLeakSecrets();

        // Act
        var none = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"), ForgejoFixture.Declaration);

        // Assert
        none.ShouldNotLeakSecrets();
        unknown.ExitCode.ShouldBe(2);
        unknown.Output.ShouldContain("no registration with that owner and name", StringComparison.Ordinal);
        none.ExitCode.ShouldBe(2);
        none.Output.ShouldContain("has no runners section", StringComparison.Ordinal);
        f.Forge.Requests.Where(static r => r.Path != "/api/v1/user").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_credential_changes_nothing_and_the_retry_succeeds()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        var file = Path.Join(dir.Path, "token");
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");

        // Act
        var wrong = await ForgejoRunnerSteps.Mint(f, "acme", "ci", file, delegateToken: "wrong-token");

        // Assert
        wrong.ShouldNotLeakSecrets();
        wrong.ExitCode.ShouldBe(2);
        f.Forge.Runners.Rows.ShouldHaveSingleItem()["id"]!.GetValue<long>().ShouldBe(1);
        File.Exists(file).ShouldBeFalse();
        var retry = await ForgejoRunnerSteps.Mint(f, "acme", "ci", file);
        retry.ShouldNotLeakSecrets();
        retry.ExitCode.ShouldBe(0, retry.Output);
    }
}
