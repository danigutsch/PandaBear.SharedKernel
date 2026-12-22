namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the camera entry is created once through the config flow from declared facts only, and never by listing flows.</summary>
public sealed class HomeAssistantCameraTests
{
    [Fact]
    public async Task Plan_and_verify_report_a_missing_entry_without_starting_a_flow()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var plan = await f.Run("camera", "plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ShouldContain("create: camera entry", StringComparison.Ordinal);
        var verifyRun = await f.Run("camera", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ShouldHaveRevokedEveryGrant();
        verifyRun.ExitCode.ShouldBe(1);
        f.Appliance.Requests.ShouldNotContain(static request => request.Contains("/flow", StringComparison.Ordinal));
        f.Appliance.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_creates_the_entry_from_the_declaration_and_a_rerun_is_a_no_op()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("camera", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Camera verified.", StringComparison.Ordinal);
        f.Appliance.Entries.ShouldBe([("mjpeg", "Hall camera")]);
        var values = f.Appliance.Submitted.ShouldHaveSingleItem();
        values["mjpeg_url"]!.GetValue<string>().ShouldBe("https://camera.fixture.test:4444/video/mjpeg");
        values["still_image_url"]!.GetValue<string>().ShouldBe("https://camera.fixture.test:4444/video/snapshot");
        values["password"]!.GetValue<string>().ShouldBe(HomeAssistantApplianceFixture.CameraPassword);
        values["verify_ssl"]!.GetValue<bool>().ShouldBeFalse();

        f.Appliance.Requests.Clear();
        var again = await f.Run("camera", "apply");
        again.ShouldNotLeakSecrets();
        again.ShouldHaveRevokedEveryGrant();
        again.ExitCode.ShouldBe(0);
        again.Output.ShouldContain("No changes.", StringComparison.Ordinal);
        f.Appliance.Requests.ShouldNotContain(static request => request.StartsWith("POST /api/config", StringComparison.Ordinal));
        var verifyRun = await f.Run("camera", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ShouldHaveRevokedEveryGrant();
        verifyRun.ExitCode.ShouldBe(0);
        f.Appliance.Entries.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Only_the_entries_of_the_camera_handler_count_and_foreign_flows_are_never_touched()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Entries.Add(("other", "Hall camera"));

        // Act, Assert
        var applyRun = await f.Run("camera", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(0);
        f.Appliance.Entries.Count.ShouldBe(2);
        f.Appliance.Requests.ShouldNotContain(static request => request.StartsWith("GET /api/config/config_entries/flow", StringComparison.Ordinal));
        f.Appliance.Requests.Count(static request => request.StartsWith("DELETE", StringComparison.Ordinal)).ShouldBe(0);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_camera_the_appliance_cannot_reach_creates_nothing_and_aborts_only_the_started_flow()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.RefuseCamera = true;

        // Act
        var result = await f.Run("camera", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.Appliance.Entries.ShouldBeEmpty();
        f.Appliance.Requests.ShouldContain("DELETE /api/config/config_entries/flow/abc123");
    }

    [Fact]
    public async Task An_acknowledged_but_missing_entry_fails_the_independent_readback()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.IgnoreWrites = true;

        // Act, Assert
        var applyRun = await f.Run("camera", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData("CAMERA_CREDENTIAL")]
    [InlineData("ADMIN_CREDENTIAL")]
    public async Task A_missing_credential_is_refused_before_any_request(string reference)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Secrets.Remove(reference);

        // Act, Assert
        var applyRun = await f.Run("camera", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_declared_port_paths_and_certificate_check_are_the_ones_submitted()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var camera = HomeAssistantApplianceFixture.Camera.Replace("4444", "8443", StringComparison.Ordinal).Replace("/video/mjpeg", "/live", StringComparison.Ordinal)
            .Replace("/video/snapshot", "/still.jpg", StringComparison.Ordinal).Replace("verifyCertificate: false", "verifyCertificate: true", StringComparison.Ordinal);
        var applyRun = await f.Run("camera", "apply", f.Declaration(camera: camera));

        // Assert
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(0);
        var values = f.Appliance.Submitted.ShouldHaveSingleItem();
        values["mjpeg_url"]!.GetValue<string>().ShouldBe("https://camera.fixture.test:8443/live");
        values["still_image_url"]!.GetValue<string>().ShouldBe("https://camera.fixture.test:8443/still.jpg");
        values["verify_ssl"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Theory]
    [InlineData("  address: camera.fixture.test\n", "")]
    [InlineData("address: camera.fixture.test", "address: https://camera.fixture.test")]
    [InlineData("address: camera.fixture.test", "address: camera.fixture.test/path")]
    [InlineData("address: camera.fixture.test", "address: ~")]
    [InlineData("passwordRef: CAMERA_CREDENTIAL", "passwordRef: A=B")]
    [InlineData("  passwordRef: CAMERA_CREDENTIAL", "  password: literal")]
    [InlineData("port: 4444", "port: 0")]
    [InlineData("port: 4444", "port: 70000")]
    [InlineData("streamPath: /video/mjpeg", "streamPath: video")]
    [InlineData("  port: 4444\n", "")]
    [InlineData("  streamPath: /video/mjpeg\n", "")]
    [InlineData("  stillPath: /video/snapshot\n", "")]
    [InlineData("\n  verifyCertificate: false", "")]
    [InlineData("verifyCertificate: false", "verifyCertificate: maybe")]
    [InlineData("streamPath: /video/mjpeg", "streamPath: //other.test/x")]
    [InlineData("stillPath: /video/snapshot", "stillPath: /a?b=c")]
    [InlineData("username: viewer", "username: viewer\n  extra: field")]
    [InlineData("address: camera.fixture.test", "address: '::1'")]
    [InlineData("streamPath: /video/mjpeg", "streamPath: '/a b'")]
    [InlineData("streamPath: /video/mjpeg", "streamPath: '/a#b'")]
    [InlineData("stillPath: /video/snapshot", "stillPath: /x\\y")]
    [InlineData("port: 4444", "port: -1")]
    [InlineData("address: camera.fixture.test", "address: 'bad host'")]
    public async Task An_incomplete_or_unusable_camera_declaration_is_refused_before_any_credential_or_request(string source, string replacement)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var declaration = f.Declaration(camera: HomeAssistantApplianceFixture.Camera.Replace(source, replacement, StringComparison.Ordinal));

        // Act
        var result = await f.Run("camera", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.SecretReads.ShouldBeEmpty();
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_site_without_a_camera_section_is_refused_by_the_camera_commands_only()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var declaration = f.Declaration(camera: string.Empty);
        var applyRun = await f.Run("camera", "apply", declaration);

        // Assert
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
        var planRun = await f.Run("accounts", "plan", declaration);
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(0);
    }
}
