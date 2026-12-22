namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declaration is validated completely before a credential is read or a request is made.</summary>
public sealed class JellyfinDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("endpoint: https://media.example.test", "endpoint: http://media.example.test")]
    [InlineData("endpoint: https://media.example.test", "endpoint: https://user@media.example.test")]
    [InlineData("endpoint: https://media.example.test", "endpoint: https://media.example.test/jellyfin")]
    [InlineData("endpoint: https://media.example.test", "endpoint: https://media.example.test/?x=1")]
    [InlineData("endpoint: https://media.example.test", "endpoint: media.example.test")]
    [InlineData("deviceId: fixture-device", "deviceId: 'bad\"device'")]
    [InlineData("passwordRef: ADMIN_REF", "passwordRef: PASSWORD=hunter2")]
    [InlineData("passwordRef: ADMIN_REF", "passwordRef: two words")]
    [InlineData("passwordRef: ADMIN_REF", "passwordRef: 1STARTS_WITH_DIGIT")]
    [InlineData("passwordRef: ADMIN_REF", "password: hunter2")]
    [InlineData("previousPasswordRef: PREVIOUS_REF", "previousPasswordRef: ADMIN_REF")]
    [InlineData("passwordRef: ALICE_REF", "passwordRef: BOB_REF")]
    [InlineData("name: keeper", "name: ' keeper'")]
    [InlineData("serverName: fixture-lab", "serverName: ~")]
    [InlineData("metadataCountryCode: DE", "metadataCountryCode: DEU")]
    [InlineData("enableAutomaticPortMapping: false", "enableAutomaticPortMapping: 'no'")]
    [InlineData("enableUpnp: false", "enableUpnp: maybe")]
    [InlineData("enableUpnp: false", "enableUpnp: false\n  enableIpv9: true")]
    [InlineData("knownProxies: [192.0.2.10]", "knownProxies: [192.0.2.10, 192.0.2.10]")]
    [InlineData("knownProxies: [192.0.2.10]", "knownProxies: ['not an address']")]
    [InlineData("localNetworkSubnets: [192.0.2.0/24, 100.64.0.0/10]", "localNetworkSubnets: [192.0.2.0/99]")]
    [InlineData("localNetworkSubnets: [192.0.2.0/24, 100.64.0.0/10]", "localNetworkSubnets: [media.example.test]")]
    [InlineData("hardwareDecodingCodecs: [h264, hevc]", "hardwareDecodingCodecs: [h264!]")]
    [InlineData("lockout: 5", "lockout: 0")]
    [InlineData("lockout: 5", "lockout: 21")]
    [InlineData("lockout: 5", "lockout: -1")]
    [InlineData("disableUnlisted: true", "disableUnlisted: sometimes")]
    [InlineData("- name: bob", "- name: ALICE")]
    [InlineData("- name: bob", "- name: keeper")]
    [InlineData("- name: bob", "- name: KEEPER")]
    [InlineData("collectionType: movies", "collectionType: Movies")]
    [InlineData("path: /media/Films", "path: media/Films")]
    [InlineData("path: /media/Films", "path: C:")]
    [InlineData("path: /media/Films", "path: 'C:media'")]
    [InlineData("path: /media/Films", "path: '1:/media'")]
    [InlineData("collectionType: movies", "collectionType: moviesmoviesmoviesmoviesmoviesmovies")]
    [InlineData("- name: bob", "- name: bob-with-a-user-name-that-is-longer-than-sixty-four-characters-in-total-yes")]
    [InlineData("libraries:\n  - name: Films", "libraries:\n  - name: Films\n    collectionType: movies\n    path: /media/Other\n  - name: films")]
    [InlineData("libraries:", "libraries: not-a-list\nignored:")]
    [InlineData("users:", "users: !tagged")]
    [InlineData("network:", "network: {}\nunused:")]
    public async Task Invalid_declarations_never_read_a_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var fixture = new JellyfinFixture();

        // Act
        var data = JellyfinFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(JellyfinFixture.Declaration);
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var result = await fixture.Run(verb, data);
            result.ShouldNotLeakSecrets();
            result.ShouldNotHaveWrittenUnlessApplying();
            result.ExitCode.ShouldBe(2);
            result.Output.ShouldContain("Invalid Jellyfin site declaration", StringComparison.Ordinal);
        }

        fixture.ShouldHaveTouchedNothing();
    }

    [Theory]
    [InlineData("path: /media/Films", "path: 'C:\\Media\\Films'")]
    [InlineData("path: /media/Films", "path: 'D:/Media/Films'")]
    public async Task A_folder_on_a_windows_server_is_a_valid_absolute_path(string source, string valid)
    {
        // Arrange
        using var fixture = JellyfinFixture.Converged();

        // Act
        var result = await fixture.Run("plan", JellyfinFixture.Declaration.Replace(source, valid, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("is not one of its folders", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_setting_value_longer_than_the_limit_is_refused()
    {
        // Arrange
        using var fixture = new JellyfinFixture();

        // Act
        var data = JellyfinFixture.Declaration.Replace("hardwareDecodingCodecs: [h264, hevc]", "qsvDevice: " + new string('d', 300), StringComparison.Ordinal);
        var planned = await fixture.Run("plan", data);

        // Assert
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.Output.ShouldContain("Invalid Jellyfin site declaration", StringComparison.Ordinal);
        fixture.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_required_section_is_refused()
    {
        // Arrange
        using var fixture = new JellyfinFixture();

        // Act
        var data = JellyfinFixture.Declaration[..JellyfinFixture.Declaration.IndexOf("wizard:", StringComparison.Ordinal)];
        var planned = await fixture.Run("plan", data);

        // Assert
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.ExitCode.ShouldBe(2);
        fixture.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task An_oversized_or_missing_declaration_is_refused()
    {
        // Arrange
        using var fixture = new JellyfinFixture();

        // Act, Assert
        var planned = await fixture.Run("plan", JellyfinFixture.Declaration + new string('#', 300_000));
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.ExitCode.ShouldBe(2);
        using var empty = new TemporaryDirectory();
        var root = new System.CommandLine.RootCommand { JellyfinCommandLine.Create() };
        var run = await InventoryCommandHarness.Capture(root.Parse(["jellyfin", "plan", "--site", Path.Join(empty.Path, "absent-jellyfin-site.yml")]));
        run.ShouldFail(2, "Invalid Jellyfin site declaration.");
        fixture.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_loopback_origin_may_skip_encryption_and_a_byte_order_mark_is_accepted()
    {
        // Arrange
        using var fixture = JellyfinFixture.Converged();

        // Act
        var data = "﻿" + JellyfinFixture.Declaration.Replace("https://media.example.test", "http://127.0.0.1:8096", StringComparison.Ordinal);
        var verified = await fixture.Run("verify", data);

        // Assert
        verified.ShouldNotLeakSecrets();
        verified.ShouldNotHaveWrittenUnlessApplying();
        verified.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_minimal_declaration_with_no_optional_section_is_valid_and_leaves_everything_else_alone()
    {
        // Arrange
        using var fixture = JellyfinFixture.Converged();
        var data = JellyfinFixture.Declaration[..JellyfinFixture.Declaration.IndexOf("network:", StringComparison.Ordinal)].Replace("  previousPasswordRef: PREVIOUS_REF\n", string.Empty, StringComparison.Ordinal);
        fixture.Server.Network["EnableUPnP"] = true;

        // Act
        var result = await fixture.Run("verify", data);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        fixture.Server.Requests.Select(static request => request.Path).ShouldNotContain("/System/Configuration/network");
        fixture.Server.Requests.Select(static request => request.Path).ShouldNotContain("/Users");
        fixture.Server.Requests.Select(static request => request.Path).ShouldNotContain("/Library/VirtualFolders");
    }

    [Fact]
    public async Task A_missing_password_variable_stops_before_any_request()
    {
        // Arrange
        using var fixture = new JellyfinFixture();
        fixture.Secrets.Remove("BOB_REF");

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("BOB_REF is not set", StringComparison.Ordinal);
        fixture.Transports.ShouldBe(0);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Values_over_their_limits_are_refused_before_any_credential_is_read()
    {
        // Arrange
        using var fixture = new JellyfinFixture();
        var cases = new[]
        {
            ("serverName: fixture-lab", "serverName: " + new string('s', 65)),
            ("uiCulture: en-US", "uiCulture: " + new string('c', 17)),
            ("preferredMetadataLanguage: en", "preferredMetadataLanguage: " + new string('l', 17)),
            ("deviceId: fixture-device", "deviceId: " + new string('d', 65)),
            ("passwordRef: ADMIN_REF", "passwordRef: " + new string('R', 129)),
            ("name: Films", "name: " + new string('n', 129)),
            ("name: Films", "name: Films\n    collectionType: movies\n    path: /media/Other\n  - name: Series\n    collectionType: tvshows\n    path: /media/Films\n  - name: Spare"),
            ("path: /media/Films", "path: /" + new string('p', 1030)),
            ("lockout: 5", "lockout: 5\n  extra: 1")
        };

        // Act
        foreach (var (source, invalid) in cases)
        {
            var data = JellyfinFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);
            data.ShouldNotBe(JellyfinFixture.Declaration, source);
            var planned = await fixture.Run("plan", data);
            planned.ShouldNotLeakSecrets();
            planned.ShouldNotHaveWrittenUnlessApplying();
            planned.Output.ShouldContain("Invalid Jellyfin site declaration", StringComparison.Ordinal);
        }

        // Assert
        fixture.ShouldHaveStartedNothing();
    }

    [Fact]
    public async Task The_default_command_reads_the_passwords_from_the_process_environment()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "site.yml");
        await File.WriteAllTextAsync(path, JellyfinFixture.Declaration.Replace("ADMIN_REF", "JELLYFIN_TEST_REF_THAT_IS_NOT_SET", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var root = new System.CommandLine.RootCommand { JellyfinCommandLine.Create() };

        // Act
        var run = await InventoryCommandHarness.Capture(root.Parse(["jellyfin", "verify", "--site", path]));

        // Assert
        run.ShouldFail(2, "JELLYFIN_TEST_REF_THAT_IS_NOT_SET is not set");
    }
}
