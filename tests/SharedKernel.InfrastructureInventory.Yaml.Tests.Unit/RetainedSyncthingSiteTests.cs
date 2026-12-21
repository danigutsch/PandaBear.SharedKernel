using System.Security.Cryptography;
using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the distinct existing-identity placement through the normal versioned site reader.</summary>
public sealed class RetainedSyncthingSiteTests
{
    private static string Site => File.ReadAllText(Path.Join(AppContext.BaseDirectory, "Fixtures", "retained-syncthing.yaml"));


    [Fact]
    public void Reads_the_retained_native_peer_without_supplying_replacement_identity_material()
    {
        // Act
        var service = InventoryYamlReader.Read(Site).ShouldBeSuccess().Services.ShouldHaveSingleItem();

        // Assert
        service.Credentials.ShouldBeEmpty();
        service.StorageRoot.ShouldBe("/srv/amber/native");
    }

    [Theory]
    [InlineData("/srv/amber/content", "/srv/amber/native/content")]
    [InlineData("/synchronized", "/etc")]
    [InlineData("retained/config.xml", "../config.xml")]
    [InlineData("receiveonly", "unknown")]
    [InlineData("18884", "22141")]
    public void Refuses_unsafe_or_ambiguous_retained_declarations(string before, string after)
    {
        // Act, Assert
        InventoryYamlReader.Read(Site.Replace(before, after, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("original", true)]
    [InlineData("wrong-digest", false)]
    [InlineData("missing-file", false)]
    [InlineData("passwordless", false)]
    [InlineData("wrong-user", false)]
    [InlineData("ambiguous-gui", false)]
    [InlineData("wrong-folder", false)]
    [InlineData("wrong-mode", false)]
    [InlineData("wrong-peer", false)]
    [InlineData("tcp-only", false)]
    [InlineData("version", false)]
    [InlineData("namespace", false)]
    [InlineData("marker", false)]
    [InlineData("auth-mode", false)]
    [InlineData("disabled", false)]
    [InlineData("tls", false)]
    [InlineData("missing-local", false)]
    [InlineData("unknown-folder-id", false)]
    [InlineData("missing-folder", false)]
    [InlineData("wrong-root", false)]
    [InlineData("explicit-marker", true)]
    [InlineData("no-key", false)]
    [InlineData("unenforced", false)]
    [InlineData("tcp-and-quic", true)]
    [InlineData("doctype", false)]
    public async Task Verifies_exact_private_review_bytes_and_native_policy_with_redacted_diagnostics(string change, bool valid)
    {
        // Arrange
        using var scratch = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var declared = (RetainedSyncthingService)InventoryYamlReader.Read(Site).ShouldBeSuccess().Services.ShouldHaveSingleItem();
        var member = declared.Folders.ShouldHaveSingleItem().Devices.ShouldHaveSingleItem();
        var gui = $"""
            <gui enabled="true" tls="false"><user>custodian</user><password>$2b$10${new string('A', 53)}</password><apikey>fixture-private-value</apikey></gui>
            """;
        var xml = $"""
            <configuration version="52">{gui}<device id="{declared.DeviceId}"/><device id="{member}"/>
            <folder id="collected" path="/synchronized/incoming" type="receiveonly"><device id="{declared.DeviceId}"/><device id="{member}"/></folder>
            <options><listenAddress>default</listenAddress></options></configuration>
            """;
        xml = change switch
        {
            "passwordless" => xml.Replace("password>", "unused>", StringComparison.Ordinal),
            "wrong-user" => xml.Replace("custodian", "unreviewed", StringComparison.Ordinal),
            "ambiguous-gui" => xml.Replace(gui, gui + gui, StringComparison.Ordinal),
            "wrong-folder" => xml.Replace("/synchronized/incoming", "/synchronized/another", StringComparison.Ordinal),
            "wrong-mode" => xml.Replace("receiveonly", "sendreceive", StringComparison.Ordinal),
            "wrong-peer" => xml.Replace(member, "unknown", StringComparison.Ordinal),
            "tcp-only" => xml.Replace("default", "tcp://0.0.0.0:22000", StringComparison.Ordinal),
            "version" => xml.Replace("version=\"52\"", "version=\"51\"", StringComparison.Ordinal),
            "namespace" => xml.Replace("<options>", "<options xmlns=\"urn:other\">", StringComparison.Ordinal),
            "marker" => xml.Replace("</folder>", "<markerName>different</markerName></folder>", StringComparison.Ordinal),
            "disabled" => xml.Replace("enabled=\"true\"", "enabled=\"false\"", StringComparison.Ordinal),
            "tls" => xml.Replace("tls=\"false\"", "tls=\"true\"", StringComparison.Ordinal),
            "missing-local" => xml.Replace($"<device id=\"{declared.DeviceId}\"/>", "<device/>", StringComparison.Ordinal),
            "unknown-folder-id" => xml.Replace("id=\"collected\"", string.Empty, StringComparison.Ordinal),
            "missing-folder" => xml.Replace("folder ", "dormant ", StringComparison.Ordinal).Replace("</folder>", "</dormant>", StringComparison.Ordinal),
            "wrong-root" => xml.Replace("configuration", "backup", StringComparison.Ordinal),
            "explicit-marker" => xml.Replace("</folder>", "<markerName>.stfolder</markerName></folder>", StringComparison.Ordinal),
            "auth-mode" => xml.Replace("</gui>", "<authMode>ldap</authMode></gui>", StringComparison.Ordinal),
            "no-key" => xml.Replace("fixture-private-value", string.Empty, StringComparison.Ordinal),
            "unenforced" => xml.Replace("</gui>", "<insecureAdminAccess>true</insecureAdminAccess></gui>", StringComparison.Ordinal),
            "tcp-and-quic" => xml.Replace("default", "tcp://0.0.0.0:22000</listenAddress><listenAddress>quic://0.0.0.0:22000", StringComparison.Ordinal),
            "doctype" => "<!DOCTYPE configuration []>" + xml,
            _ => xml,
        };
        var dir = Directory.CreateDirectory(Path.Join(scratch.Path, "retained"));
        if (change != "missing-file")
        {
            await File.WriteAllTextAsync(Path.Join(dir.FullName, "config.xml"), xml, ct);
        }

        var service = change == "wrong-digest" ? declared : declared with { ConfigSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(xml))) };

        // Act
        var result = await RetainedSyncthingConfiguration.Verify(scratch.Path, service, ct);

        // Assert
        result.IsSuccess.ShouldBe(valid);
        if (!valid)
        {
            result.ErrorDetails!.Detail!.Contains("fixture-private-value", StringComparison.Ordinal).ShouldBeFalse();
        }
    }
}
