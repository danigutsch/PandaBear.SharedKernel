using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises malformed and ambiguous authoritative messages independently of the administration API.</summary>
public sealed class AuthoritativeDnsWireTests
{
    private const string Header = ";; ->>HEADER<<- opcode: QUERY, status: NOERROR, id: 21\n";
    private const string Flags = ";; flags: qr aa; QUERY: 1\n";
    private const string Answer = ";; ANSWER SECTION:\nnode.test. 360 CLASS1 TYPE1 \\# 4 C000020B\n";
    private const string Authority = ";; AUTHORITY SECTION:\n";
    private const string Soa = "test. 360 CLASS1 TYPE6 \\# 28 026E7300027270000000000100000002000000030000000400000005\n";

    [Theory]
    [InlineData(Header + Header + Flags + Answer)]
    [InlineData(Header + Flags + Flags + Answer)]
    [InlineData(Header + Flags + Answer + Answer)]
    [InlineData(Header + Flags + Answer + Authority + Soa + Authority + Soa)]
    public void Ambiguous_native_messages_cannot_supply_a_positive_answer(string response)
    {
        // Arrange
        var record = new AuthoritativeDnsRecord("node.test", new DnsAddressData("192.0.2.11"), 360, false, null);

        // Act, Assert
        AuthoritativeDnsReadback.Matches(response, "test", record).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Soa, true)]
    [InlineData("test. 0 CLASS1 TYPE6 \\# 22 00000000000100000002000000030000000400000005", true)]
    [InlineData(Soa + Soa, false)]
    [InlineData("test. 360 CLASS1 TYPE6 \\# 4 ABCDABCD", false)]
    [InlineData("test. 360 CLASS1 TYPE6 TRAILER 1 00", false)]
    [InlineData("test. 360 CLASS1 TYPE6 \\# 2 XX", false)]
    [InlineData("test. 360 CLASS1 TYPE6 \\# 1 XX", false)]
    [InlineData("test. 360 CLASS1 TYPE6 \\# 24 006100000000000100000002000000030000000400000005", false)]
    [InlineData("test. 360 CLASS1 TYPE6 \\# 22 0000000000010000000200000003000000040000000500", false)]
    [InlineData("test. -1 CLASS1 TYPE6 \\# 22 00000000000100000002000000030000000400000005", false)]
    [InlineData("elsewhere. 360 CLASS1 TYPE6 \\# 22 00000000000100000002000000030000000400000005", false)]
    [InlineData("test. 360 CLASS1 TYPE2 \\# 22 00000000000100000002000000030000000400000005", false)]
    public void Disabled_owner_requires_one_well_formed_negative_zone_soa(string row, bool expected)
    {
        // Arrange
        var record = new AuthoritativeDnsRecord("node.test", new DnsAddressData("192.0.2.11"), 360, true, null);

        // Act, Assert
        AuthoritativeDnsReadback.Matches(Header + Flags + Authority + row, "test", record).ShouldBe(expected);
    }

    [Theory]
    [InlineData("02C3A90161", true)]
    [InlineData("03C3A961", true)]
    [InlineData("04C3A961", false)]
    [InlineData("03C3A962", false)]
    [InlineData("01C3", false)]
    [InlineData("04C3A96161", false)]
    public void Txt_verifies_each_counted_utf8_string_in_the_wire_payload(string hex, bool expected)
    {
        // Arrange
        var record = new AuthoritativeDnsRecord("node.test", new DnsTextData("éa"), 360, false, null);
        ArgumentNullException.ThrowIfNull(hex);

        // Act
        var row = $";; ANSWER SECTION:\nnode.test. 360 CLASS1 TYPE16 \\# {hex.Length / 2} {hex}";

        // Assert
        AuthoritativeDnsReadback.Matches(Header + Flags + row, "test", record).ShouldBe(expected);
    }

    [Theory]
    [InlineData("nas.test", "000100021234034E4153047465737400", true)]
    [InlineData(".", "00010002123400", true)]
    [InlineData(".", "0001000212340000", false)]
    [InlineData(".", "000100021234", false)]
    [InlineData(".", "00020002123400", false)]
    [InlineData(".", "00010003123400", false)]
    [InlineData(".", "00010002123500", false)]
    [InlineData("nas.test", "000100021234036E61", false)]
    [InlineData("nas.test", "000100021234026E6173047465737400", false)]
    [InlineData("nas.test", "00010002123403626164047465737400", false)]
    [InlineData("nas.test", "000100021234036E6173047465737401", false)]
    public void Srv_verifies_fields_the_entire_target_and_the_root_terminator(string target, string hex, bool expected)
    {
        // Arrange
        var record = new AuthoritativeDnsRecord("node.test", new DnsServiceData(1, 2, 0x1234, target), 360, false, null);
        ArgumentNullException.ThrowIfNull(hex);

        // Act
        var row = $";; ANSWER SECTION:\nnode.test. 360 CLASS1 TYPE33 \\# {hex.Length / 2} {hex}";

        // Assert
        AuthoritativeDnsReadback.Matches(Header + Flags + row, "test", record).ShouldBe(expected);
    }
}
