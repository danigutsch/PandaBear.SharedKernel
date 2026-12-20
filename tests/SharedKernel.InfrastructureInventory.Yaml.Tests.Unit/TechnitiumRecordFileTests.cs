using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Checks native zone identity, inherited TTLs, per-type data, unmanaged policy and bounded text inputs.</summary>
public sealed class TechnitiumRecordFileTests
{
    private const string Site = """
        technitium_dns:
          default_record_ttl: 600
          zones:
            - name: Example.Test.
              records:
                - {name: Example.Test., ip: 192.0.2.1}
                - {name: '*.example.test', type: TXT, text: 'site text', comments: '  owner  ', disabled: true}
              allow_unmanaged:
                - {name: 'dhcp-[0-9]?.example.test', reason: leased}
            - name: other.test
              default_record_ttl: 180
              records:
                - {name: _svc._tcp.other.test, type: SRV, priority: 0, weight: 65535, port: 0, target: '.', ttl: 30}
        """;

    [Fact]
    public async Task Reads_bom_canonical_wildcards_inheritance_and_the_native_service_root_target()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "zones.yml");
        await File.WriteAllTextAsync(path, Site, new UTF8Encoding(true), TestContext.Current.CancellationToken);

        // Act
        var result = await TechnitiumRecordFile.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var zones = result.ShouldBeSuccess();
        zones.Select(zone => zone.Name).ShouldBe(["example.test", "other.test"]);
        zones[0].Records[0].Data.ShouldBe(new DnsAddressData("192.0.2.1"));
        zones[0].Records[0].Ttl.ShouldBe(600);
        zones[0].Records[1].Name.ShouldBe("*.example.test");
        zones[0].Records[1].Disabled.ShouldBeTrue();
        zones[0].Records[1].Comments.ShouldBe("owner");
        zones[0].Records[1].Data.ShouldBe(new DnsTextData("site text"));
        zones[0].AllowUnmanaged.ShouldHaveSingleItem().Type.ShouldBe("A");
        zones[1].Records[0].Data.ShouldBe(new DnsServiceData(0, 65535, 0, "."));
        zones[1].Records[0].Ttl.ShouldBe(30);
    }

    [Theory]
    [InlineData("- name: other.test", "- name: EXAMPLE.TEST.")]
    [InlineData("{name: '*.example.test', type: TXT, text: 'site text', comments: '  owner  ', disabled: true}", "{name: example.test, ip: 192.0.2.2}")]
    [InlineData("name: Example.Test.", "name: ''")]
    [InlineData("*.example.test", "foo.*.example.test")]
    [InlineData("target: '.'", "target: bad!.test")]
    [InlineData("target: '.'", "target: '.' , ip: 192.0.2.2")]
    [InlineData("dhcp-[0-9]?.example.test", "dhcp/$name")]
    [InlineData("reason: leased", "reason: leased, type: AAAA")]
    [InlineData("192.0.2.1", "192.000.2.1")]
    [InlineData(" 600", " unknown")]
    [InlineData("weight: 65535", "weight: -1")]
    [InlineData("allow_unmanaged:", "unused_policy:")]
    public async Task Rejects_ambiguous_names_incompatible_native_fields_and_invalid_scalars(string find, string replacement)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "invalid.yml");
        await File.WriteAllTextAsync(path, Site.Replace(find, replacement, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        // Act
        var result = await TechnitiumRecordFile.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(1048577)]
    public async Task Rejects_empty_invalid_utf8_and_oversized_declarations(int size)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "invalid.yml");
        var bytes = new byte[size];
        Array.Fill(bytes, (byte)0xff);
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

        // Act
        var result = await TechnitiumRecordFile.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }
}
