using SharedKernel.InfrastructureInventory;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks that failed native record or wire inputs cannot authorize a change or confirm an answer.</summary>
public sealed class DnsRecordValidationTests
{
    [Theory]
    [InlineData("type: Primary", "type: Secondary")]
    [InlineData("ip: 192.0.2.12", "ip: 192.0.2.999")]
    [InlineData("ip: 192.0.2.12", "ip: ::1")]
    [InlineData("ip: 192.0.2.12", "ip: 192.0.2.12, port: 23")]
    [InlineData("stopped.workshop.test", "nas.workshop.test")]
    [InlineData("nas.workshop.test, ip", "outside.test, ip")]
    [InlineData("reason: DHCP", "reason: ' '")]
    [InlineData("type: TXT", "type: CNAME")]
    [InlineData("text: salut", "text: ''")]
    [InlineData("priority: 2", "priority: 65536")]
    [InlineData("disabled: true", "disabled: off")]
    [InlineData("default_record_ttl: 360", "default_record_ttl: -1")]
    [InlineData("technitium_dns:", "technitium_dns: invalid\nother:")]
    [InlineData("name: workshop.test\n", "name: work..test\n")]
    public async Task Invalid_declarations_refuse_the_operation_before_credential_resolution(string find, string replacement)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "bad.yml");
        await File.WriteAllTextAsync(path, DnsRecordFixture.Yaml.Replace(find, replacement, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        // Act
        var result = await Invoke("dns-records", "summary", "--records", path);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldContain("DNS declaration", StringComparison.Ordinal);
        result.Error.ShouldNotContain("workshop.test", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("aa", "NOERROR", "node.test. 360 CLASS1 TYPE1 \\# 4 C000020B", true)]
    [InlineData("ra", "NOERROR", "node.test. 360 CLASS1 TYPE1 \\# 4 C000020B", false)]
    [InlineData("aa tc", "NOERROR", "node.test. 360 CLASS1 TYPE1 \\# 4 C000020B", false)]
    [InlineData("aa", "SERVFAIL", "node.test. 360 CLASS1 TYPE1 \\# 4 C000020B", false)]
    [InlineData("aa", "NOERROR", "other.test. 360 CLASS1 TYPE1 \\# 4 C000020B", false)]
    [InlineData("aa", "NOERROR", "node.test. 359 CLASS1 TYPE1 \\# 4 C000020B", false)]
    [InlineData("aa", "NOERROR", "node.test. 360 CLASS1 TYPE1 \\# 3 C000020B", false)]
    [InlineData("aa", "NOERROR", "node.test. 360 CLASS1 TYPE1 \\# 4 INVALID0", false)]
    [InlineData("aa", "NOERROR", "node.test. 360 CLASS1 TYPE1 \\# 4 C000020C", false)]
    public void Readback_requires_the_untruncated_authoritative_answer_for_the_exact_owner_class_type_ttl_and_bytes(
        string flags, string status, string answer, bool valid)
    {
        // Arrange
        var record = new AuthoritativeDnsRecord("node.test", new DnsAddressData("192.0.2.11"), 360, false, null);

        // Act
        var text = $";; ->>HEADER<<- opcode: QUERY, status: {status}, id: 21\n;; flags: qr {flags}; QUERY: 1\n;; ANSWER SECTION:\n{answer}";

        // Assert
        AuthoritativeDnsReadback.Matches(text, "test", record).ShouldBe(valid);
    }

    [Theory]
    [InlineData("NXDOMAIN", "test.", true)]
    [InlineData("NOERROR", "test.", true)]
    [InlineData("NXDOMAIN", "unrelated.test.", false)]
    [InlineData("SERVFAIL", "test.", false)]
    public void Disabled_records_require_authoritative_negative_evidence_for_the_selected_zone(string status, string authority, bool valid)
    {
        // Arrange
        var record = new AuthoritativeDnsRecord("node.test", new DnsAddressData("192.0.2.11"), 360, true, null);

        // Act
        var text = $";; ->>HEADER<<- opcode: QUERY, status: {status}, id: 21\n;; flags: qr aa; QUERY: 1\n;; AUTHORITY SECTION:\n{authority} 360 CLASS1 TYPE6 \\# 28 026E7300027270000000000100000002000000030000000400000005";

        // Assert
        AuthoritativeDnsReadback.Matches(text, "test", record).ShouldBe(valid);
    }
}
