namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Requires a single complete authoritative zone apex answer before trusting its unsigned SOA serial.</summary>
public sealed class DnsSoaAnswerTests
{
    private const string Header = ";; ->>HEADER<<- opcode: QUERY, status: NOERROR, id: 21";
    private const string Flags = ";; flags: qr aa; QUERY: 1, ANSWER: 1, AUTHORITY: 0";
    private const string Wire = "026E7300026D6200FFFFFFFF00000E1000000258000151800000012C";
    private const string Record = @"lab.test. 480 CLASS1 TYPE6 \# 28 " + Wire;
    private const string Response = Header + "\n" + Flags + "\n;; ANSWER SECTION:\n" + Record;

    [Fact]
    public void Reads_the_full_unsigned_serial_and_accepts_zero()
    {
        // Act, Assert
        DnsSoaAnswer.Serial(Response, "LAB.test").ShouldBe(uint.MaxValue);
        DnsSoaAnswer.Serial(Response.Replace("FFFFFFFF", "00000000", StringComparison.Ordinal), "lab.test").ShouldBe(0u);
    }

    [Theory]
    [InlineData("NOERROR", "SERVFAIL")]
    [InlineData("opcode: QUERY", "opcode: UPDATE")]
    [InlineData("qr aa", "qr")]
    [InlineData("qr aa", "aa")]
    [InlineData("qr aa", "qr aa tc")]
    [InlineData("lab.test.", "other.test.")]
    [InlineData(" 480 ", " -1 ")]
    [InlineData("CLASS1", "CLASS3")]
    [InlineData("TYPE6", "TYPE1")]
    [InlineData(@"\#", "TXT")]
    [InlineData(" 28 ", " 29 ")]
    [InlineData(" 28 ", " 21 ")]
    [InlineData("026E73", "406E73")]
    [InlineData("026E73", "C00073")]
    [InlineData("026D62", "FE6D62")]
    [InlineData("026D62", "0Z6D62")]
    [InlineData("ANSWER SECTION:", "AUTHORITY SECTION:")]
    [InlineData("026E7300", "00000000")]
    public void Refuses_malformed_or_ambiguous_wire_evidence(string previous, string replacement)
    {
        // Act, Assert
        DnsSoaAnswer.Serial(Response.Replace(previous, replacement, StringComparison.Ordinal), "lab.test").ShouldBeNull();
    }

    [Theory]
    [InlineData(Header)]
    [InlineData(Flags)]
    [InlineData(";; ANSWER SECTION:")]
    [InlineData(Record)]
    public void Refuses_additional_responses_and_duplicate_answers(string extra)
    {
        // Act, Assert
        DnsSoaAnswer.Serial(Response + "\n" + extra, "lab.test").ShouldBeNull();
    }
}
