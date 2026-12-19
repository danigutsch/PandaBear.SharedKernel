namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Runs the generated shell SDK bootstrap against fake network tools and emulated platforms.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class SdkBootstrapShellTests
{
    [UnixFact]
    public async Task Installed_exact_sdk_requires_no_network()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.SetInstalledVersion("10.0.303");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("10.0.303 is already installed", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixFact]
    public async Task Missing_sdk_requires_explicit_install_opt_in()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("--install", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
        scope.DirectoryExists("bin/sharedkernel-dotnet").ShouldBeFalse();
    }

    [UnixFact]
    public async Task Verified_install_into_a_directory_preserves_existing_files()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeTrue();
        scope.FileExists("install/sdk/10.0.302/marker").ShouldBeTrue();
        scope.ReadFile("install/dotnet").ShouldBe("existing host");
        var requests = scope.ReadFile("web.log");
        requests.ShouldContain("https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json", StringComparison.Ordinal);
        requests.ShouldContain("/Sdk/10.0.303/", StringComparison.Ordinal);
        Directory.GetFileSystemEntries(scope.PathFor("tmp")).ShouldBeEmpty("the staged download is removed after the installation");
    }

    [UnixFact]
    public async Task Default_install_places_the_verified_sdk_under_the_repository()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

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

    [UnixFact]
    public async Task Failed_download_names_the_host_and_URL_that_failed()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install", failDownloads: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json", StringComparison.Ordinal);
        result.StandardError.ShouldContain("host builds.dotnet.microsoft.com", StringComparison.Ordinal);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeFalse();
    }

    [UnixFact]
    public async Task Verified_install_supports_copy_with_a_boolean_update_option()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.UseCopyWithoutUpdateArgument();

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeTrue();
        scope.ReadFile("install/dotnet").ShouldBe("existing host");
    }

    [UnixFact]
    public async Task An_install_that_leaves_no_sdk_behind_is_reported_as_failed()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.UseCopyThatCopiesNothing();

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("failed to install .NET SDK 10.0.303", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Checksum_mismatch_never_installs_an_unverified_sdk()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteMetadata(hash: new string('0', 128));

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("SHA-512 verification failed", StringComparison.Ordinal);
        scope.DirectoryExists(scope.DefaultTarget).ShouldBeFalse();
    }

    [UnixFact]
    public async Task An_archive_that_cannot_be_extracted_never_installs_an_sdk()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.CorruptArchive();
        scope.WriteMetadata();

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Failed to extract the verified .NET SDK archive", StringComparison.Ordinal);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_verified_archive_without_the_pinned_sdk_never_installs()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.UseArchiveWithoutSdk();

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("does not contain .NET SDK 10.0.303", StringComparison.Ordinal);
        scope.DirectoryExists(scope.DefaultTarget).ShouldBeFalse();
    }

    [UnixFact]
    public async Task Explicit_global_JSON_selects_its_exact_sdk_without_network()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteAlternateGlobalJson();
        scope.SetInstalledVersion("10.0.304");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, globalJson: "alternate.json");

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("10.0.304 is already installed", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixFact]
    public async Task Missing_global_JSON_is_reported()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, globalJson: "absent.json");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("global.json not found", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("""{"sdk":{"version":"10.0"}}""")]
    [InlineData("""{"sdk":{"version":"latest"}}""")]
    [InlineData("""{"sdk":{"version":"10.0.303/../x"}}""")]
    [InlineData("""{"sdk":{"version":10}}""")]
    [InlineData("""{"sdk":{}}""")]
    public async Task A_pin_that_is_not_an_exact_version_is_rejected(string content)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteFile("alternate.json", content);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, globalJson: "alternate.json");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("must specify an exact SDK version", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task Help_describes_the_interface_without_network(string option)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.RunShell(TestContext.Current.CancellationToken, option);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("--install", StringComparison.Ordinal);
        result.StandardOutput.ShouldContain("--global-json PATH", StringComparison.Ordinal);
        result.StandardOutput.ShouldContain("--install-dir PATH", StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixFact]
    public async Task An_unknown_option_prints_the_usage_and_fails()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.RunShell(TestContext.Current.CancellationToken, "--bogus\u001b[31m");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Usage: bootstrap-dotnet.sh", StringComparison.Ordinal);
        result.StandardError.ShouldContain("unknown option: --bogus[31m", StringComparison.Ordinal);
        result.StandardError.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("--global-json")]
    [InlineData("--install-dir")]
    public async Task An_option_without_a_value_is_rejected(string option)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var missing = await scope.RunShell(TestContext.Current.CancellationToken, option);
        var empty = await scope.RunShell(TestContext.Current.CancellationToken, option, string.Empty);

        // Assert
        missing.ExitCode.ShouldBe(1);
        missing.StandardError.ShouldContain(option + " requires a path", StringComparison.Ordinal);
        empty.ExitCode.ShouldBe(1);
        empty.StandardError.ShouldContain(option + " requires a path", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("https://example.invalid/dotnet/Sdk/10.0.303/dotnet-sdk-10.0.303-{rid}.{ext}")]
    [InlineData("http://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.303/dotnet-sdk-10.0.303-{rid}.{ext}")]
    [InlineData("https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.304/dotnet-sdk-10.0.304-{rid}.{ext}")]
    [InlineData("https://builds.dotnet.microsoft.com.example.invalid/dotnet/Sdk/10.0.303/dotnet-sdk-10.0.303-{rid}.{ext}")]
    public async Task An_untrusted_archive_URL_is_rejected_before_downloading(string template)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(template);
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteMetadata(url: template.Replace("{rid}", scope.Rid, StringComparison.Ordinal).Replace("{ext}", scope.Extension, StringComparison.Ordinal));

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Unexpected SDK download URL", StringComparison.Ordinal);
        scope.ReadFile("web.log").ShouldNotContain("/Sdk/", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("not a hash")]
    [InlineData("")]
    public async Task A_checksum_that_is_not_hexadecimal_is_rejected_before_downloading(string hash)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteMetadata(hash: hash);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("no valid SHA-512 checksum", StringComparison.Ordinal);
        scope.ReadFile("web.log").ShouldNotContain("/Sdk/", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Metadata_without_a_matching_archive_is_rejected()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteMetadata(rid: "plan9-x64");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("no unique 10.0.303 SDK archive for " + scope.Rid, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Downloads_use_secure_transport_without_redirects_and_with_size_and_time_limits()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        var calls = scope.ReadFile("web.log.args").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        calls.Length.ShouldBe(2);
        calls[0].ShouldContain("--max-time 60 --max-filesize 16777216", StringComparison.Ordinal);
        calls[1].ShouldContain("--max-time 1200 --max-filesize 2147483648", StringComparison.Ordinal);
        foreach (var call in calls)
        {
            call.ShouldContain("--proto =https", StringComparison.Ordinal);
            call.ShouldNotContain("--location", StringComparison.Ordinal);
        }
    }

    [UnixFact]
    public async Task An_occupied_default_directory_is_never_overwritten()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        scope.WriteFile(scope.DefaultTarget + "/marker", "existing");

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("occupied", StringComparison.Ordinal);
        scope.ReadFile(scope.DefaultTarget + "/marker").ShouldBe("existing");
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_concurrent_installation_is_refused_and_its_reservation_is_kept()
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        Directory.CreateDirectory(scope.PathFor(scope.DefaultTarget + ".lock"));

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("could not reserve", StringComparison.Ordinal);
        scope.DirectoryExists(scope.DefaultTarget + ".lock").ShouldBeTrue();
        scope.FileExists("web.log").ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(PowerShellPlatform.Windows, "win", "zip")]
    [InlineData(PowerShellPlatform.MacOS, "osx", "tar.gz")]
    [InlineData(PowerShellPlatform.Linux, "linux", "tar.gz")]
    public async Task Install_downloads_and_unpacks_the_archive_of_the_platform(PowerShellPlatform platform, string os, string extension)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false, platform);

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install");

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.FileExists("install/sdk/10.0.303/dotnet.dll").ShouldBeTrue();
        scope.FileExists("install/sdk/10.0.302/marker").ShouldBeTrue();
        scope.ReadFile("web.log").ShouldContain($"/Sdk/10.0.303/dotnet-sdk-10.0.303-{os}-", StringComparison.Ordinal);
        scope.ReadFile("web.log").ShouldContain("." + extension, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("Linux", "x86_64", "ldd (musl libc)", "linux-musl-x64")]
    [InlineData("Linux", "aarch64", "ldd (fixture glibc)", "linux-arm64")]
    [InlineData("Linux", "armv7l", "ldd (fixture glibc)", "linux-arm")]
    [InlineData("Darwin", "arm64", "", "osx-arm64")]
    [InlineData("Linux", "i686", "ldd (fixture glibc)", "linux-x86")]
    public async Task The_runtime_identifier_follows_the_operating_system_and_architecture(string kernel, string machine, string ldd, string expected)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        var environment = new Dictionary<string, string?> { ["FAKE_UNAME_S"] = kernel, ["FAKE_UNAME_M"] = machine, ["FAKE_LDD"] = ldd };

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, installDir: "install", extra: environment);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain($"no unique 10.0.303 SDK archive for {expected}", StringComparison.Ordinal, "the requested identifier is part of the lookup message");
    }

    [UnixTheory]
    [InlineData("Plan9", "x86_64", "operating system")]
    [InlineData("Linux", "riscv64", "architecture")]
    public async Task An_unsupported_platform_is_rejected_before_any_download(string kernel, string machine, string expected)
    {
        // Arrange
        using var scope = await SdkBootstrapScope.Create(powershell: false);
        var environment = new Dictionary<string, string?> { ["FAKE_UNAME_S"] = kernel, ["FAKE_UNAME_M"] = machine };

        // Act
        var result = await scope.Run(TestContext.Current.CancellationToken, install: true, extra: environment);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("unsupported .NET SDK bootstrap " + expected, StringComparison.Ordinal);
        scope.FileExists("web.log").ShouldBeFalse();
    }
}
