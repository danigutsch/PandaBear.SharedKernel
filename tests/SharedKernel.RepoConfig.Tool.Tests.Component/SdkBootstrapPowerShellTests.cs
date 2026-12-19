namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Runs the generated PowerShell SDK bootstrap against fake network commands and emulated platforms.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class SdkBootstrapPowerShellTests
{
    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Installed_exact_sdk_requires_no_network(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.SetInstalledVersion("10.0.303");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("10.0.303 is already installed", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Missing_sdk_requires_explicit_install_opt_in(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("-Install", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
        scope.DirectoryExists("bin/sharedkernel-dotnet").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Windows, "win", "zip")]
    [InlineData(PowerShellPlatform.MacOS, "osx", "tar.gz")]
    [InlineData(PowerShellPlatform.Linux, "linux", "tar.gz")]
    public async Task Install_into_a_directory_unpacks_the_archive_of_the_platform_and_preserves_existing_files(PowerShellPlatform platform, string os, string extension)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeTrue();
        scope.FileExists("install/sdk/10.0.302/marker").ShouldBeTrue();
        scope.ReadFile("install/dotnet").ShouldBe("existing host");
        var requests = scope.ReadFile("web.log");
        requests.ShouldContain("https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json", StringComparison.Ordinal);
        requests.ShouldContain($"/Sdk/10.0.303/dotnet-sdk-10.0.303-{os}-", StringComparison.Ordinal);
        requests.ShouldContain("." + extension, StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Default_install_places_the_verified_sdk_under_the_repository(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var installation = await scope.Run(TestContext.Current.CancellationToken, install: true);
        File.Delete(scope.PathFor("web.log"));
        var verification = await scope.Run(TestContext.Current.CancellationToken);

        // Assert
        installation.ExitCode.ShouldBe(0, installation.StandardError);
        installation.StandardOutput.ShouldContain("Installed SDK 10.0.303", StringComparison.Ordinal);
        scope.FileExists(scope.DefaultTarget + "/sdk/10.0.303/dotnet.dll").ShouldBeTrue();
        scope.FileExists(scope.DefaultTarget + ".lock").ShouldBeFalse();
        verification.ExitCode.ShouldBe(0, verification.StandardError);
        verification.StandardOutput.ShouldContain("already installed at", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Failed_download_names_the_host_and_URL_that_failed(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install", failDownloads: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json", StringComparison.Ordinal);
        result.StandardError.ShouldContain("host builds.dotnet.microsoft.com", StringComparison.Ordinal);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task An_install_that_leaves_no_sdk_behind_is_reported_as_failed(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        var environment = new Dictionary<string, string?> { ["FAKE_COPY_NOTHING"] = "true" };

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install", extra: environment);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("failed to install .NET SDK 10.0.303", StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Windows)]
    [InlineData(PowerShellPlatform.MacOS)]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Checksum_mismatch_never_installs_an_unverified_sdk(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteMetadata(hash: new string('0', 128));

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("SHA-512 verification failed", StringComparison.Ordinal);
        scope.DirectoryExists(scope.DefaultTarget).ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Windows)]
    [InlineData(PowerShellPlatform.MacOS)]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task An_archive_that_cannot_be_extracted_never_installs_an_sdk(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.CorruptArchive();
        scope.WriteMetadata();

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Failed to extract the verified .NET SDK archive", StringComparison.Ordinal);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task A_verified_archive_without_the_pinned_sdk_never_installs(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.UseArchiveWithoutSdk();

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("does not contain .NET SDK 10.0.303", StringComparison.Ordinal);
        scope.DirectoryExists(scope.DefaultTarget).ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Explicit_global_JSON_selects_its_exact_sdk_without_network(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteAlternateGlobalJson();
        scope.SetInstalledVersion("10.0.304");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, globalJson: "alternate.json");

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("10.0.304 is already installed", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Missing_global_JSON_is_reported(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, globalJson: "absent.json");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("global.json not found", StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData("""{"sdk":{"version":"10.0"}}""")]
    [InlineData("""{"sdk":{"version":"latest"}}""")]
    [InlineData("""{"sdk":{"version":"10.0.303/../x"}}""")]
    [InlineData("""{"sdk":{"version":10}}""")]
    [InlineData("""{"sdk":{}}""")]
    [InlineData("""{}""")]
    public async Task A_pin_that_is_not_an_exact_version_is_rejected(string content)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true);
        scope.WriteFile("alternate.json", content);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, globalJson: "alternate.json");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("must specify an exact SDK version", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task A_global_JSON_that_is_not_JSON_is_reported(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteFile("alternate.json", "{ not json");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, globalJson: "alternate.json");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("unable to read sdk.version", StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Help_describes_the_interface_without_network(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, help: true);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("-Install", StringComparison.Ordinal);
        result.StandardOutput.ShouldContain("-GlobalJson PATH", StringComparison.Ordinal);
        result.StandardOutput.ShouldContain("-InstallDir PATH", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData("https://example.invalid/dotnet/Sdk/10.0.303/dotnet-sdk-10.0.303-{rid}.{ext}")]
    [InlineData("http://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.303/dotnet-sdk-10.0.303-{rid}.{ext}")]
    [InlineData("https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.304/dotnet-sdk-10.0.304-{rid}.{ext}")]
    [InlineData("https://builds.dotnet.microsoft.com.example.invalid/dotnet/Sdk/10.0.303/dotnet-sdk-10.0.303-{rid}.{ext}")]
    public async Task An_untrusted_archive_URL_is_rejected_before_downloading(string template)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(template);
        using var scope = await SdkBootstrapScope.Create(powershell: true);
        scope.WriteMetadata(url: template.Replace("{rid}", scope.Rid, StringComparison.Ordinal).Replace("{ext}", scope.Extension, StringComparison.Ordinal));

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Unexpected SDK download URL", StringComparison.Ordinal);
        scope.ReadFile("web.log").ShouldNotContain("/Sdk/", StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData("not a hash")]
    [InlineData("")]
    public async Task A_checksum_that_is_not_hexadecimal_is_rejected_before_downloading(string hash)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true);
        scope.WriteMetadata(hash: hash);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("no valid SHA-512 checksum", StringComparison.Ordinal);
        scope.ReadFile("web.log").ShouldNotContain("/Sdk/", StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Metadata_without_a_matching_archive_is_rejected(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteMetadata(rid: "plan9-x64");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("no unique 10.0.303 SDK archive for " + scope.Rid, StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Metadata_that_is_not_JSON_is_rejected(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteFile("metadata.json", "{ not json");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("no unique 10.0.303 SDK archive", StringComparison.Ordinal);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task Downloads_forbid_redirects_and_carry_time_limits(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        var calls = scope.ReadFile("web.log.args").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Trim()).ToArray();
        calls.ShouldBe(["redirects=0 timeout=60", "redirects=0 timeout=1200"]);
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task A_download_beyond_the_size_limit_is_discarded(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        var environment = new Dictionary<string, string?> { ["FAKE_WEB_OVERSIZE"] = "true" };

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, extra: environment);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("larger than 16777216 bytes", StringComparison.Ordinal);
        scope.DirectoryExists(scope.DefaultTarget).ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task An_occupied_default_directory_is_never_overwritten(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteFile(scope.DefaultTarget + "/marker", "existing");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("occupied", StringComparison.Ordinal);
        scope.ReadFile(scope.DefaultTarget + "/marker").ShouldBe("existing");
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData(PowerShellPlatform.Linux)]
    public async Task A_concurrent_installation_is_refused_and_its_reservation_is_kept(PowerShellPlatform platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true, platform);
        scope.WriteFile(scope.DefaultTarget + ".lock", string.Empty);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("could not reserve", StringComparison.Ordinal);
        scope.FileExists(scope.DefaultTarget + ".lock").ShouldBeTrue();
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixPowerShellTheory]
    [InlineData("None")]
    public async Task An_unsupported_operating_system_is_rejected_before_any_download(string platform)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: true);
        var environment = new Dictionary<string, string?> { ["FAKE_PS_PLATFORM"] = platform };

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, extra: environment);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("unsupported .NET SDK bootstrap operating system", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }
}
