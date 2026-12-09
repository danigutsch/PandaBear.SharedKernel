namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the restore credential comes from the restored config or a private app-token file, and that anything unsafe or incomplete fails.</summary>
public sealed class OpenCloudRestoreCredentialTests
{
    [Fact]
    public async Task A_missing_config_file_means_the_config_half_did_not_restore()
    {
        using var fixture = new OpenCloudRestoreFixture();
        File.Delete(Path.Join(fixture.ConfigDirectory, "opencloud.yaml"));

        var result = await fixture.Verify(fixture.Declaration());

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("config half of the backup did not restore", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("idm:\n  service_user_passwords:\n    idm_password: x\n")]
    [InlineData("idm:\n  service_user_passwords:\n    admin_password: ''\n")]
    [InlineData("idm:\n  service_user_passwords:\n    admin_password:\n      nested: map\n")]
    [InlineData("idm:\n  other: 1\n")]
    [InlineData("idm: scalar\n")]
    [InlineData("- a list\n")]
    [InlineData("idm: [unterminated\n")]
    [InlineData("")]
    public async Task A_config_that_carries_no_admin_password_fails_without_a_request(string config)
    {
        using var fixture = new OpenCloudRestoreFixture();
        await File.WriteAllTextAsync(Path.Join(fixture.ConfigDirectory, "opencloud.yaml"), config, TestContext.Current.CancellationToken);

        var result = await fixture.Verify(fixture.Declaration());

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("carries no idm.service_user_passwords.admin_password", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_config_that_is_not_valid_text_or_is_oversized_carries_no_password()
    {
        using var fixture = new OpenCloudRestoreFixture();
        await File.WriteAllBytesAsync(Path.Join(fixture.ConfigDirectory, "opencloud.yaml"), [0xff, 0xfe, 0xfd], TestContext.Current.CancellationToken);

        var invalid = await fixture.Verify(fixture.Declaration());
        await File.WriteAllTextAsync(Path.Join(fixture.ConfigDirectory, "opencloud.yaml"), new string('#', 1_100_000), TestContext.Current.CancellationToken);
        var oversized = await fixture.Verify(fixture.Declaration());

        invalid.Exit.ShouldBe(1);
        oversized.Exit.ShouldBe(1);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_config_with_a_wrong_password_fails_the_login()
    {
        using var fixture = new OpenCloudRestoreFixture();
        await File.WriteAllTextAsync(Path.Join(fixture.ConfigDirectory, "opencloud.yaml"), OpenCloudRestoreFixture.Configuration("another-install"), TestContext.Current.CancellationToken);

        var result = await fixture.Verify(fixture.Declaration());

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("answered 401", StringComparison.Ordinal);
        result.Error.ShouldNotContain("another-install", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_private_app_token_file_logs_in_instead_of_the_config_password()
    {
        using var fixture = new OpenCloudRestoreFixture();
        var token = fixture.Server.Issue("admin");
        var path = await fixture.WritePrivate("admin.token", token + "\n");
        File.Delete(Path.Join(fixture.ConfigDirectory, "opencloud.yaml"));

        var result = await fixture.Verify(fixture.Declaration(token: path));

        result.Exit.ShouldBe(0, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n")]
    public async Task An_empty_app_token_file_is_refused(string content)
    {
        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("admin.token", content);

        var result = await fixture.Verify(fixture.Declaration(token: path));

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("missing or unsafe", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_app_token_file_that_does_not_exist_or_is_a_directory_is_refused()
    {
        using var fixture = new OpenCloudRestoreFixture();

        var absent = await fixture.Verify(fixture.Declaration(token: fixture.InDirectory("absent.token")));
        var directory = await fixture.Verify(fixture.Declaration(token: fixture.ConfigDirectory));

        absent.Exit.ShouldBe(1);
        directory.Exit.ShouldBe(1);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_app_token_file_larger_than_the_limit_is_refused()
    {
        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("big.token", new string('t', 5000));

        var result = await fixture.Verify(fixture.Declaration(token: path));

        result.Exit.ShouldBe(1);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_app_token_file_that_other_users_can_read_is_refused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var fixture = new OpenCloudRestoreFixture();
        var token = fixture.Server.Issue("admin");
        var path = await fixture.WritePrivate("open.token", token);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        var result = await fixture.Verify(fixture.Declaration(token: path));

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("missing or unsafe", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_symbolic_link_to_a_private_token_file_is_refused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var fixture = new OpenCloudRestoreFixture();
        var target = await fixture.WritePrivate("real.token", fixture.Server.Issue("admin"));
        var link = fixture.InDirectory("link.token");
        File.CreateSymbolicLink(link, target);

        var result = await fixture.Verify(fixture.Declaration(token: link));

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("missing or unsafe", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
