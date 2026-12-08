using SharedKernel.Results;

namespace SharedKernel.Installer.Tests;

/// <summary>Exercises the public and per-installation projections using synthetic site templates.</summary>
public sealed class InstallerSeedTests
{
    private const string Ubuntu = "serial: __DISK_SERIAL__\nhostname: __HOSTNAME__\nusername: __USERNAME__\npassword: __PASSWORD_HASH__\nkey: __TEMPORARY_UNLOCK__\nauthorized-keys:\n  - __SSH_PUBLIC_KEY__\n";
    private const string Debian = "__STORAGE__\nd-i passwd/username string __ACCOUNT__\nd-i passwd/user-fullname string __FULL_NAME__\nd-i preseed/late_command string KEY=__PUBLIC_KEY__ sh /cdrom/bootstrap\n";
    private const string Key = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g";

    [Theory]
    [InlineData("ssh-ed25519 AAAAA")]
    [InlineData("ssh-rsa AAAA")]
    public void Commissioned_ubuntu_refuses_invalid_or_mismatched_wire_key_blobs(string invalid)
    {
        var seed = UbuntuAutoinstall.Render(Ubuntu, new("disk", "host", "guest", invalid), new("disk", "unlock", "hash"));

        seed.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void A_private_nocloud_seed_must_check_unique_live_disks_before_storage()
    {
        var seed = UbuntuAutoinstall.Render("#cloud-config\nautoinstall:\n  version: 1\n" + string.Join('\n', Ubuntu.Split('\n').Where(static s => s.Length > 0).Select(static s => "  " + s)),
            new("disk", "host", "guest", Key), new("disk", "unlock", "hash"));

        seed.Value.ShouldContain("early-commands:", StringComparison.Ordinal);
        seed.Value.ShouldContain("udevadm", StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_ubuntu_with_quoted_scalars_only_after_disk_confirmation()
    {
        // Arrange
        var host = new UbuntuHost("ssd-2", "site-b", "operator", Key);
        var commissioning = new UbuntuCommissioning("ssd-2", "fixture : [#]", "fixture-hash");

        // Act
        var result = UbuntuAutoinstall.Render(Ubuntu, host, commissioning);

        // Assert
        result.Value.ShouldEndWith("serial: \"ssd-2\"\nhostname: \"site-b\"\nusername: \"operator\"\npassword: \"fixture-hash\"\nkey: \"fixture : [#]\"\nauthorized-keys:\n  - \"" + Key + "\"\n", StringComparison.Ordinal);
    }

    /// <summary>Indicates that the native POSIX shell and awk fixture can run.</summary>
    public static bool Posix => !OperatingSystem.IsWindows();

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    [Theory(SkipUnless = nameof(Posix), Skip = "The native installer command runs in a POSIX shell.")]
    [InlineData(0, false, 1)]
    [InlineData(1, false, 0)]
    [InlineData(2, false, 1)]
    [InlineData(1, true, 1)]
    public async Task Native_guard_requires_one_matching_whole_disk_and_a_complete_enumeration(int matches, bool interrupted, int expected)
    {
        const string record = "E: SUBSYSTEM=block\nE: DEVTYPE=disk\nE: ID_SERIAL=target\nE: ID_SERIAL_SHORT=target\n\n";
        using var directory = new SharedKernel.Testing.TemporaryDirectory();
        var records = string.Concat(Enumerable.Repeat(record, matches)) + record.Replace("DEVTYPE=disk", "DEVTYPE=partition", StringComparison.Ordinal)
            + record.Replace("ID_SERIAL=target", "ID_SERIAL=target2", StringComparison.Ordinal).Replace("ID_SERIAL_SHORT=target", "ID_SERIAL_SHORT=target2", StringComparison.Ordinal);
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "records"), records, TestContext.Current.CancellationToken);
        SharedKernel.Testing.FakeExecutable.WriteScript(Path.Combine(directory.Path, "udevadm"), "if [ \"$1\" = settle ]; then exit 0; fi\ncat records\nexit " + (interrupted ? "1" : "0"));
        SharedKernel.Testing.FakeExecutable.WriteScript(Path.Combine(directory.Path, "mktemp"), "printf '%s\\n' \"$PWD/snapshot\"");
        var seed = UbuntuAutoinstall.Render(Ubuntu, new("target", "host", "guest", Key), new("target", "unlock", "hash"));
        var entry = seed.Value.Split('\n').First(static line => line.TrimStart().StartsWith("- [", StringComparison.Ordinal));
        using var arguments = System.Text.Json.JsonDocument.Parse(entry[(entry.IndexOf('[', StringComparison.Ordinal))..]);
        var argv = arguments.RootElement.EnumerateArray().Select(static scalar => scalar.GetString()!).ToArray();
        var start = new System.Diagnostics.ProcessStartInfo(argv[0]) { WorkingDirectory = directory.Path };
        start.Environment["PATH"] = directory.Path + ":/usr/bin:/bin";
        foreach (var argument in argv.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

        var result = await new SharedKernel.Processes.SystemProcessRunner().Run(start, null, TestContext.Current.CancellationToken);

        result.ExitCode.ShouldBe(expected);
        File.Exists(Path.Combine(directory.Path, "snapshot")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("early-commands: []")]
    [InlineData("early-commands: [site-command]")]
    [InlineData("early-commands:\n  - site-command")]
    public void Live_disk_check_precedes_existing_site_commands(string existing)
    {
        var seed = UbuntuAutoinstall.Render(existing + "\n" + Ubuntu, new("disk", "host", "guest", Key), new("disk", "unlock", "hash"));

        var value = seed.Value;
        value.Split("early-commands:").Length.ShouldBe(2);
        value.IndexOf("udevadm", StringComparison.Ordinal).ShouldBeGreaterThan(0);
        if (existing is not null && existing.Contains("site-command", StringComparison.Ordinal))
        {
            value.IndexOf("site-command", StringComparison.Ordinal).ShouldBeGreaterThan(value.IndexOf("udevadm", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("early-commands: {}")]
    [InlineData("early-commands: []\nearly-commands: []")]
    [InlineData("#cloud-config")]
    public void Refuses_ambiguous_installer_commands(string prefix)
    {
        var seed = UbuntuAutoinstall.Render(prefix + "\n" + Ubuntu, new("disk", "host", "guest", Key), new("disk", "unlock", "hash"));

        seed.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Theory]
    [InlineData("ssd-1", "ssd-2")]
    [InlineData("ssd-*", "ssd-*")]
    [InlineData("[01]", "[01]")]
    [InlineData("", "")]
    public void Rejects_ambiguous_or_unconfirmed_disk(string declared, string observed)
    {
        // Act
        var result = UbuntuAutoinstall.Render(Ubuntu, new(declared, "site", "operator", Key), new(observed, "fixture", "fixture-hash"));

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Renders_preseed_with_storage_and_validated_key_blob()
    {
        // Act
        var result = DebianPreseed.Render(Debian, "d-i partman-auto/method string regular\n", "guest", "Test User", Key + " test comment");

        // Assert
        result.Value.ShouldBe("d-i partman-auto/method string regular\nd-i passwd/username string guest\nd-i passwd/user-fullname string Test User\nd-i preseed/late_command string KEY=" + Key[12..] + " sh /cdrom/bootstrap\n");
    }

    [Theory]
    [InlineData("root", "Test User", Key)]
    [InlineData("guest", "Test User\nd-i other", Key)]
    [InlineData("guest", "Test User", "ssh-ed25519 AAAAA")]
    public void Rejects_unusable_preseed_identity(string account, string fullName, string key)
    {
        // Act
        var result = DebianPreseed.Render(Debian, "storage", account, fullName, key);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Public_boot_argument_contains_only_the_public_locator()
    {
        // Act
        var result = NoCloudSource.Render("https://example.invalid:8443/seed/");

        // Assert
        result.Value.ShouldBe("'ds=nocloud;s=https://example.invalid:8443/seed/'");
    }

    [Theory]
    [InlineData("http://example.invalid/")]
    [InlineData("https://token@example.invalid/")]
    [InlineData("https://example.invalid/?access=token/")]
    [InlineData("https://example.invalid/#fragment/")]
    [InlineData("https://example.invalid/seed")]
    public void Rejects_unsupported_or_sensitive_public_locators(string address)
    {
        // Act
        var result = NoCloudSource.Render(address);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Theory]
    [InlineData("__UNKNOWN__")]
    [InlineData("__")]
    [InlineData("quoted: '__HOSTNAME__'")]
    [InlineData("value: before__HOSTNAME__")]
    [InlineData("value: __HOSTNAME__ appended")]
    public void Refuses_malformed_or_partial_scalar_insertions(string appended)
    {
        // Act
        var result = UbuntuAutoinstall.Render(Ubuntu + appended, new("disk", "host", "user", Key), new("disk", "unlock", "hash"));

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Refuses_missing_template_fields_and_private_control_characters()
    {
        // Arrange
        var host = new UbuntuHost("disk", "host", "user", Key);

        // Act
        var missing = UbuntuAutoinstall.Render("serial: __DISK_SERIAL__", host, new("disk", "unlock", "hash"));
        var invalid = UbuntuAutoinstall.Render(Ubuntu, host, new("disk", "private\nmarker", "hash"));

        // Assert
        missing.ToResult().ValidationErrors().Keys.ShouldBe(["template"]);
        invalid.ToResult().ValidationErrors()["TEMPORARY_UNLOCK"].ShouldBe(["Installer values must be nonempty and contain no control characters."]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("d-i partman-auto/method string __UNKNOWN__")]
    public void Rejects_incomplete_debian_storage(string storage)
    {
        // Act
        var result = DebianPreseed.Render(Debian, storage, "guest", "Test User", Key);

        // Assert
        result.ToResult().ValidationErrors().Keys.ShouldBe(["storage"]);
    }

    [Fact]
    public void Public_projection_cannot_accept_private_bootstrap_fields()
    {
        // Act
        var incompleteDirectory = NoCloudSource.Render("https://example.invalid/dir/--flag='value'/");
        var missing = NoCloudSource.Render("");

        // Assert
        incompleteDirectory.Status.ShouldBe(ResultStatus.Invalid);
        missing.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Public_seed_documents_contain_only_native_interactive_settings()
    {
        // Act
        var ubuntu = UbuntuAutoinstall.InteractiveSeed;
        var debian = DebianPreseed.InteractiveSeed;

        // Assert
        ubuntu.ShouldBe("#cloud-config\nautoinstall:\n  version: 1\n  interactive-sections: [\"*\"]\n");
        debian.ShouldBe("d-i auto-install/enable boolean false\nd-i debconf/priority select high\n");
    }
}
