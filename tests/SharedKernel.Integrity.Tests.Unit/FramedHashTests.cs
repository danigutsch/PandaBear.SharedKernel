using System.Text;
using System.Security.Cryptography;

namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>Tests framed hashing and canonical JSON fingerprints.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.IntegrityCapability)]
public sealed class FramedHashTests
{
    [Fact]
    public void Fields_that_join_alike_with_a_newline_hash_differently()
    {
        // Act
        var first = FramedHash.Sha256Hex("a\nb", "c");
        var second = FramedHash.Sha256Hex("a", "b\nc");

        // Assert
        first.ShouldNotBe(second);
    }

    [Fact]
    public void An_absent_field_differs_from_an_empty_one()
    {
        // Act
        var absent = FramedHash.Sha256Hex("a", null);
        var empty = FramedHash.Sha256Hex("a", string.Empty);

        // Assert
        absent.ShouldNotBe(empty);
    }

    [Fact]
    public void Splitting_one_field_into_two_changes_the_hash()
    {
        // Act
        var joined = FramedHash.Sha256Hex("ab");
        var split = FramedHash.Sha256Hex("a", "b");

        // Assert
        joined.ShouldNotBe(split);
    }

    [Fact]
    public void The_digest_is_the_sha256_of_the_documented_framing()
    {
        // Arrange
        byte[] framing = [1, 0, 0, 0, 2, (byte)'h', (byte)'i', 0];
        var expected = Convert.ToHexStringLower(SHA256.HashData(framing));

        // Act
        var digest = FramedHash.Sha256Hex("hi", null);

        // Assert
        digest.ShouldBe(expected);
    }

    [Fact]
    public void The_length_counts_utf8_bytes_so_non_ascii_text_is_unambiguous()
    {
        // Arrange
        byte[] framing = [1, 0, 0, 0, 2, 0xC3, 0xA9];
        var expected = Convert.ToHexStringLower(SHA256.HashData(framing));

        // Act
        var digest = FramedHash.Sha256Hex("é");

        // Assert
        digest.ShouldBe(expected);
    }

    [Fact]
    public void No_fields_hash_to_the_digest_of_empty_input()
    {
        // Act
        var digest = FramedHash.Sha256Hex();

        // Assert
        digest.ShouldBe(Convert.ToHexStringLower(SHA256.HashData([])));
    }

    [Fact]
    public void Typed_fields_use_their_invariant_text_forms()
    {
        // Arrange
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        var instant = new DateTimeOffset(2026, 12, 15, 10, 30, 0, TimeSpan.FromHours(2));
        using var typed = FramedHash.Sha256();
        using var text = FramedHash.Sha256();

        // Act
        var typedDigest = typed.Append(id).Append(7).Append(8L).Append(instant).FinishHex();
        var textDigest = text.Append("0f8fad5b-d9cb-469f-a165-70867728950e").Append("7").Append("8").Append("2026-12-15T10:30:00.0000000+02:00").FinishHex();

        // Assert
        typedDigest.ShouldBe(textDigest);
    }

    [Fact]
    public void A_null_typed_field_is_absent()
    {
        // Arrange
        using var typed = FramedHash.Sha256();
        using var absent = FramedHash.Sha256();

        // Act
        var typedDigest = typed.Append((Guid?)null).Append((int?)null).Append((long?)null).Append((DateTimeOffset?)null).FinishHex();
        var absentDigest = absent.AppendAbsent().AppendAbsent().AppendAbsent().AppendAbsent().FinishHex();

        // Assert
        typedDigest.ShouldBe(absentDigest);
    }

    [Fact]
    public void An_instant_restated_with_another_offset_changes_the_hash()
    {
        // Arrange
        var utc = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var shifted = utc.ToOffset(TimeSpan.FromHours(1));
        using var first = FramedHash.Sha256();
        using var second = FramedHash.Sha256();

        // Act
        var utcDigest = first.Append(utc).FinishHex();
        var shiftedDigest = second.Append(shifted).FinishHex();

        // Assert
        utcDigest.ShouldNotBe(shiftedDigest);
    }

    [Fact]
    public void Bytes_and_text_with_the_same_content_agree()
    {
        // Arrange
        using var bytes = FramedHash.Sha256();
        using var text = FramedHash.Sha256();

        // Act
        var byteDigest = bytes.Append("abc"u8).FinishHex();
        var textDigest = text.Append("abc").FinishHex();

        // Assert
        byteDigest.ShouldBe(textDigest);
    }

    [Fact]
    public void Finish_returns_the_raw_digest_and_resets_the_instance()
    {
        // Arrange
        using var hash = FramedHash.Sha256();
        hash.Append("x");

        // Act
        var first = hash.Finish();
        var second = hash.Append("x").Finish();

        // Assert
        first.Length.ShouldBe(32);
        second.ShouldBe(first);
    }

    [Fact]
    public void Matches_accepts_the_same_digest_and_refuses_another()
    {
        // Arrange
        var expected = Convert.FromHexString(FramedHash.Sha256Hex("a"));
        using var same = FramedHash.Sha256();
        using var other = FramedHash.Sha256();

        // Act
        var accepted = same.Append("a").Matches(expected);
        var refused = other.Append("b").Matches(expected);

        // Assert
        accepted.ShouldBeTrue();
        refused.ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("ZZZZ")]
    public void MatchesHex_refuses_a_value_that_is_not_a_full_lowercase_digest(string? candidate)
    {
        // Arrange
        using var hash = FramedHash.Sha256();

        // Act
        var matches = hash.Append("a").MatchesHex(candidate);

        // Assert
        matches.ShouldBeFalse();
    }

    [Fact]
    public void MatchesHex_refuses_an_uppercase_digest_and_accepts_the_lowercase_one()
    {
        // Arrange
        var expected = FramedHash.Sha256Hex("a");
        using var lower = FramedHash.Sha256();
        using var upper = FramedHash.Sha256();

        // Act
        var accepted = lower.Append("a").MatchesHex(expected);
        var refused = upper.Append("a").MatchesHex(expected.ToUpperInvariant());

        // Assert
        accepted.ShouldBeTrue();
        refused.ShouldBeFalse();
    }

    [Fact]
    public void Canonical_JSON_ignores_member_order_and_decimal_scale()
    {
        // Arrange
        var first = new PaymentPayload("b", 1.0m, [new PaymentLine("y", 2.50m), new PaymentLine("x", 3m)]);
        var second = new PaymentPayload("b", 1.00m, [new PaymentLine("y", 2.5m), new PaymentLine("x", 3.000m)]);

        // Act
        var firstDigest = PayloadFingerprints.Canonical(first);
        var secondDigest = PayloadFingerprints.Canonical(second);

        // Assert
        firstDigest.ShouldBe(secondDigest);
    }

    [Fact]
    public void Canonical_JSON_changes_with_the_value_the_array_order_and_the_text()
    {
        // Arrange
        var baseline = PayloadFingerprints.Canonical(new PaymentPayload("b", 1m, [new PaymentLine("x", 1m), new PaymentLine("y", 2m)]));

        // Act
        var otherAmount = PayloadFingerprints.Canonical(new PaymentPayload("b", 1.01m, [new PaymentLine("x", 1m), new PaymentLine("y", 2m)]));
        var otherOrder = PayloadFingerprints.Canonical(new PaymentPayload("b", 1m, [new PaymentLine("y", 2m), new PaymentLine("x", 1m)]));
        var otherText = PayloadFingerprints.Canonical(new PaymentPayload("c", 1m, [new PaymentLine("x", 1m), new PaymentLine("y", 2m)]));

        // Assert
        new[] { baseline, otherAmount, otherOrder, otherText }.Distinct().Count().ShouldBe(4);
    }

    [Fact]
    public void Canonical_JSON_writes_object_members_in_ordinal_order_at_every_depth()
    {
        // Arrange
        var bytes = new List<byte[]>();
        var input = new PaymentPayload("b", 1m, [new PaymentLine("x", 1m)]);
        var expectedJson = """{"Amount":1,"Lines":[{"Amount":1,"Name":"x"}],"Name":"b"}""";
        using var hash = FramedHash.Sha256();
        using var expected = FramedHash.Sha256();

        // Act
        var digest = hash.AppendCanonicalJson(input, PayloadJson.Default.PaymentPayload).FinishHex();
        var expectedDigest = expected.Append(Encoding.UTF8.GetBytes(expectedJson)).FinishHex();

        // Assert
        bytes.ShouldBeEmpty();
        digest.ShouldBe(expectedDigest);
    }

    [Fact]
    public void Canonical_JSON_keeps_a_number_that_does_not_fit_decimal()
    {
        // Arrange
        using var hash = FramedHash.Sha256();
        using var expected = FramedHash.Sha256();

        // Act
        var digest = hash.AppendCanonicalJson(new BigNumberPayload(1e300), PayloadJson.Default.BigNumberPayload).FinishHex();
        var expectedDigest = expected.Append("""{"Value":1E+300}"""u8).FinishHex();

        // Assert
        digest.ShouldBe(expectedDigest);
    }

    [Fact]
    public void Canonical_JSON_requires_type_information()
    {
        // Arrange
        using var hash = FramedHash.Sha256();

        // Act
        var append = () => hash.AppendCanonicalJson(new BigNumberPayload(1), null!);

        // Assert
        append.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void An_hmac_instance_requires_a_key()
    {
        // Act
        var create = () => FramedHash.HmacSha256(null!);

        // Assert
        create.ShouldThrow<ArgumentNullException>();
    }
}
