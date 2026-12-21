using SharedKernel.ServiceRecovery;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the offline restore proof through the operator command tree.</summary>
public sealed class SyncthingRestoreCommandTests
{
    [Fact]
    public async Task Empty_restore_refuses_without_disclosing_the_device_or_folder()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var other = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.Write(other.Path);

        // Act
        var run = await SyncthingRestoreFixture.Invoke(root.Path, device, "offline-witness");

        // Assert
        run.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Fact]
    public async Task Restored_pair_registration_and_every_folder_are_verified_without_disclosing_them()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.Write(root.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);

        // Act
        var result = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos", "Archive", "/sync/mail");

        // Assert
        result.ShouldSucceedQuietly();
        result.Output.Trim().ShouldBe("{\"folders\":3}");
        var refused = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos", "unrestored");
        refused.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Fact]
    public async Task An_expected_device_ID_outside_the_native_form_is_refused_by_name_without_disclosing_it()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.Write(root.Path);

        // Act
        SyncthingRestoreFixture.WriteConfig(root.Path, device);

        // Assert
        foreach (var spelling in new[] { device.Replace("-", string.Empty, StringComparison.Ordinal), string.Join(' ', device.Split('-')), device.ToLowerInvariant(), device[..^1] + (device[^1] == 'A' ? 'B' : 'A'), "short" })
        {
            var result = await SyncthingRestoreFixture.Invoke(root.Path, spelling, "photos");
            result.ExitCode.ShouldBe(2);
            result.Output.ShouldBeEmpty();
            result.Error.Trim().ShouldBe("The expected device ID is not a native Syncthing device ID: eight groups of seven upper-case base32 characters separated by dashes, with valid check digits.");
        }
    }

    [Fact]
    public async Task Platform_tls_verifies_an_rsa_identity_and_rejects_another_rsa_key()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var other = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.WriteRsa(root.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);

        // Act
        var verified = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");

        // Assert
        verified.ShouldSucceed();
        verified.Output.Trim().ShouldBe("{\"folders\":3}");
        _ = SyncthingRestoreFixture.WriteRsa(other.Path);
        File.Copy(Path.Join(other.Path, "key.pem"), Path.Join(root.Path, "key.pem"), true);
        var refused = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");
        refused.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Fact]
    public async Task Native_ed25519_seed_must_derive_the_certificate_key()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var other = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.WriteEd25519(root.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);

        // Act
        var success = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");

        // Assert
        success.ShouldSucceed();
        success.Output.Trim().ShouldBe("{\"folders\":3}");
        _ = SyncthingRestoreFixture.WriteEd25519(other.Path);
        var key = Path.Join(root.Path, "key.pem");
        File.Copy(Path.Join(other.Path, "key.pem"), key, true);
        var refused = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");
        refused.ShouldBeRefusedWithRedactedDiagnostic();
        _ = SyncthingRestoreFixture.Write(other.Path);
        File.Copy(Path.Join(other.Path, "key.pem"), key, true);
        var refused2 = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");
        refused2.ShouldBeRefusedWithRedactedDiagnostic();
        using var stale = System.Security.Cryptography.ECDsa.Create();
        await File.WriteAllTextAsync(key, stale.ExportPkcs8PrivateKeyPem(), TestContext.Current.CancellationToken);
        var refused3 = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");
        refused3.ShouldBeRefusedWithRedactedDiagnostic();
        SyncthingRestoreFixture.WriteShortSeed(key);
        var refused4 = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");
        refused4.ShouldBeRefusedWithRedactedDiagnostic();
        await File.WriteAllTextAsync(key, System.Security.Cryptography.PemEncoding.WriteString("PRIVATE KEY", [1, 2]), TestContext.Current.CancellationToken);
        var refused5 = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");
        refused5.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Fact]
    public async Task Refuses_a_matching_private_key_encoded_with_an_indefinite_length_that_the_native_service_cannot_load()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.WriteEd25519(root.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);
        SyncthingRestoreFixture.WriteIndefiniteKey(root.Path);

        // Act
        var run = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");

        // Assert
        run.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Theory]
    [InlineData(0, true, false, false, 0)]
    [InlineData(1, false, true, false, 0)]
    [InlineData(1, true, true, false, 0)]
    [InlineData(1, false, true, true, 1)]
    [InlineData(0, false, true, false, 1)]
    [InlineData(2, false, false, false, 1)]
    public async Task Validates_optional_private_key_fields_and_always_proves_the_seed(int version, bool attributes, bool publicKey, bool replaceSeed, int expected)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.WriteEd25519(root.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);
        SyncthingRestoreFixture.WriteOptionalKey(root.Path, version, attributes, publicKey, replaceSeed);

        // Act
        var result = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");

        // Assert
        result.ExitCode.ShouldBe(expected);
        result.Error.ShouldNotContain(device, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refuses_a_truncated_child_inside_an_otherwise_complete_optional_attribute(bool nestedValue)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.WriteEd25519(root.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);
        SyncthingRestoreFixture.WriteBrokenAttributes(root.Path, nestedValue);

        // Act
        var run = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");

        // Assert
        run.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Theory]
    [InlineData("missing-member")]
    [InlineData("empty-key")]
    [InlineData("oversized-key")]
    [InlineData("invalid-key")]
    [InlineData("unpaired-key")]
    [InlineData("foreign-identity")]
    [InlineData("no-registration")]
    [InlineData("nested-folder")]
    [InlineData("unexpected-root")]
    [InlineData("invalid-xml")]
    [InlineData("doctype")]
    public async Task Incomplete_or_foreign_restore_refuses_without_disclosing_native_values(string fault)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var foreign = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.Write(root.Path);
        var foreignDevice = SyncthingRestoreFixture.Write(foreign.Path);
        SyncthingRestoreFixture.WriteConfig(root.Path, device);
        var key = Path.Join(root.Path, "key.pem");
        var config = Path.Join(root.Path, "config.xml");
        switch (fault)
        {
            case "missing-member":
                File.Delete(config);
                break;
            case "empty-key":
                await File.WriteAllBytesAsync(key, [], TestContext.Current.CancellationToken);
                break;
            case "oversized-key":
                await File.WriteAllBytesAsync(key, new byte[65537], TestContext.Current.CancellationToken);
                break;
            case "invalid-key":
                await File.WriteAllTextAsync(key, "invalid", TestContext.Current.CancellationToken);
                break;
            case "unpaired-key":
                File.Copy(Path.Join(foreign.Path, "key.pem"), key, true);
                break;
            case "foreign-identity":
                device = foreignDevice;
                break;
            case "no-registration":
                SyncthingRestoreFixture.WriteConfig(root.Path, foreignDevice);
                break;
            case "nested-folder":
                await File.WriteAllTextAsync(config, $"<configuration><device id='{device}'><folder id='photos'/></device></configuration>", TestContext.Current.CancellationToken);
                break;
            case "unexpected-root":
                await File.WriteAllTextAsync(config, "<other/>", TestContext.Current.CancellationToken);
                break;
            case "invalid-xml":
                await File.AppendAllTextAsync(config, "<bad>", TestContext.Current.CancellationToken);
                break;
            case "doctype":
                await File.WriteAllTextAsync(config, "<!DOCTYPE configuration [<!ENTITY x 'test'>]><configuration/>", TestContext.Current.CancellationToken);
                break;
        }

        // Act
        var run = await SyncthingRestoreFixture.Invoke(root.Path, device, "photos");

        // Assert
        run.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [UnixFact]
    public async Task Linked_member_or_ancestor_refuses_an_otherwise_valid_restored_pair()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var original = Directory.CreateDirectory(Path.Join(root.Path, "original", "config")).FullName;
        var device = SyncthingRestoreFixture.Write(original);
        SyncthingRestoreFixture.WriteConfig(original, device);
        var linked = Directory.CreateSymbolicLink(Path.Join(root.Path, "linked"), Path.GetDirectoryName(original)!);
        var refused = await SyncthingRestoreFixture.Invoke(Path.Join(linked.FullName, "config"), device, "photos");
        refused.ShouldBeRefusedWithRedactedDiagnostic();
        var key = Path.Join(original, "key.pem");
        File.Move(key, key + ".retained");
        File.CreateSymbolicLink(key, key + ".retained");

        // Act
        var run = await SyncthingRestoreFixture.Invoke(original, device, "photos");

        // Assert
        run.ShouldBeRefusedWithRedactedDiagnostic();
    }

    [Fact]
    public async Task Cancellation_and_empty_folder_declarations_refuse_verification()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var other = new TemporaryDirectory();
        var device = SyncthingRestoreFixture.Write(other.Path);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        Func<Task> canceled = async () => await SyncthingRestore.Verify(root.Path, device, [], cancellation.Token);

        // Assert
        await canceled.ShouldThrowAssignableTo<OperationCanceledException>();
        var invalid = await SyncthingRestore.Verify(root.Path, device, [], TestContext.Current.CancellationToken);
        invalid.TryGetError(out _).ShouldBeTrue();
        var refused = await SyncthingRestoreFixture.Invoke(root.Path, device, " ");
        refused.ShouldBeRefusedWithRedactedDiagnostic();
    }
}
