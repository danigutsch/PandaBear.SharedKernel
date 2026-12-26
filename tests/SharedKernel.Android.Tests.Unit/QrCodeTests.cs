using System.Text;
using static SharedKernel.Android.Tests.Unit.QrSamples;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>
/// Tests the QR encoder. The files in <c>Vectors</c> were produced by QRCoder 1.9.0, an independent encoder, with error correction level M; no reader decoded them.
/// </summary>
[Trait(TestTraitNames.CapabilityName, "QrCodes")]
public sealed class QrCodeTests
{
    [Fact]
    public void The_correction_codewords_match_the_worked_example_of_the_standard()
    {
        // Arrange
        var data = Convert.FromHexString("10200C566180EC11EC11EC11EC11EC11");

        // Act
        var correction = ReedSolomon.Correction(data, 10);

        // Assert
        Convert.ToHexString(correction).ShouldBe("A524D4C1ED36C7872C55");
    }

    [Theory]
    [InlineData("short.svg", Short)]
    [InlineData("query.svg", Query)]
    public void An_image_equals_the_reference_image(string vector, string content)
    {
        // Act
        var svg = Encode(content).ToSvg(6);

        // Assert
        svg.ShouldBe(Vector(vector));
    }

    [Fact]
    public void A_code_with_two_lengths_of_blocks_equals_the_reference_matrix()
    {
        // Act
        var code = Encode(Short + Letters(170, 0));

        // Assert
        code.Version.ShouldBe(10);
        Rows(code).ShouldBe(Vector("version-10.txt"));
    }

    [Fact]
    public void The_largest_content_of_every_version_equals_the_reference_matrix()
    {
        // Arrange
        int[] capacities =
        [
            14, 26, 42, 62, 84, 106, 122, 152, 180, 213, 251, 287, 331, 362, 412, 450, 504, 560, 624, 666,
            711, 779, 857, 911, 997, 1059, 1125, 1190, 1264, 1370, 1452, 1538, 1628, 1722, 1809, 1911, 1989, 2099, 2213, 2331,
        ];

        // Act
        var digests = capacities.Select(static (capacity, index) => Encode(Letters(capacity, index + 1))).Select(static code => $"{code.Version} {Digest(code)}\n");

        // Assert
        string.Concat(digests).ShouldBe(Vector("versions.txt"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(23)]
    [InlineData(40)]
    public void The_fixed_patterns_and_the_format_bits_are_in_place(int version)
    {
        // Act
        var structure = new QrStructure(Encode(Letters(new QrVersion(version).DataLength - 3, 0)));

        // Assert
        structure.Code.Version.ShouldBe(version);
        structure.HasFinderPatterns.ShouldBeTrue();
        structure.HasTimingPatterns.ShouldBeTrue();
        structure.IsDarkModuleSet.ShouldBeTrue();
        structure.FormatCopies.ShouldBe((structure.ExpectedFormat, structure.ExpectedFormat));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(32)]
    [InlineData(40)]
    public void Each_block_is_divisible_by_the_generator(int number)
    {
        // Arrange
        QrVersion version = new(number);
        var content = Encoding.ASCII.GetBytes(Letters(version.DataLength - 3, number));

        // Act
        var blocks = QrStructure.Blocks(QrCodewords.Create(content, version), version);

        // Assert
        blocks.ShouldHaveCount(version.BlockCount);
        blocks.SelectMany(block => QrStructure.Syndromes(block, version.CorrectionLength)).ShouldNotContain(static syndrome => syndrome != 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(QrCode.MaxBytes + 1)]
    public void Content_without_a_version_is_refused(int length)
    {
        // Act
        Func<object?> act = () => QrCode.Encode(new byte[length]);
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain("1 to 2331 bytes", StringComparison.Ordinal);
    }
}
