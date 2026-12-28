using Microsoft.Extensions.Options;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves that a bad key ring is refused with a message that names the fault and never holds key text.</summary>
public sealed class SecretProtectionOptionsTests
{
    private const string KeyIdRule = "1 to 32 characters of A-Z, a-z, 0-9, '.', '_' and '-'";
    private static readonly string Good = SecretRings.Key(7);

    /// <summary>Gets each bad ring with the failure that it must report.</summary>
    public static TheoryData<string, string, string, string> BadRings => new()
    {
        { string.Empty, "k1", Good, $"The current key id must have {KeyIdRule}." },
        { "a key", "k1", Good, $"The current key id must have {KeyIdRule}." },
        { "k1", string.Empty, Good, $"Every key needs an id with {KeyIdRule}." },
        { "k1", "a-key-id-of-thirty-three-character", Good, $"Every key needs an id with {KeyIdRule}." },
        { "k1", "k/1", Good, $"Every key needs an id with {KeyIdRule}." },
        { "k1", "k1", string.Empty, "The key 'k1' must be 32 bytes as Base64." },
        { "k1", "k1", "not base64 !", "The key 'k1' must be 32 bytes as Base64." },
        { "k1", "k1", Convert.ToBase64String(new byte[16]), "The key 'k1' must be 32 bytes as Base64." },
        { "k1", "k1", Convert.ToBase64String(new byte[31]), "The key 'k1' must be 32 bytes as Base64." },
        { "k1", "k1", Convert.ToBase64String(new byte[33]), "The key 'k1' must be 32 bytes as Base64." },
        { "k2", "k1", Good, "The current key id 'k2' names no key." },
    };

    [Theory]
    [MemberData(nameof(BadRings))]
    public void A_bad_ring_is_refused_with_the_fault_and_without_key_text(string current, string id, string key, string failure)
    {
        // Arrange
        var options = SecretRings.Options(current, (id, key));

        // Act
        var result = new SecretProtectionOptionsValidator().Validate(null, options);

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldBe(failure);
        Action create = () => _ = new SecretProtectorProvider(Options.Create(options));
        create.ShouldThrow<OptionsValidationException>().Message.ShouldBe(failure);
    }

    [Fact]
    public void A_ring_without_keys_a_missing_key_and_a_repeated_ID_are_refused()
    {
        // Arrange
        var validator = new SecretProtectionOptionsValidator();
        var missing = SecretRings.Options("k1");
        missing.Keys.Add(null!);

        // Act
        var empty = validator.Validate(null, SecretRings.Options("k1"));

        // Assert
        empty.FailureMessage.ShouldBe("At least one key is required.");
        validator.Validate(null, missing).FailureMessage.ShouldBe($"Every key needs an id with {KeyIdRule}.");
        validator.Validate(null, SecretRings.Options("k1", ("k1", Good), ("k1", SecretRings.Key(9)))).FailureMessage.ShouldBe("The key id 'k1' is used more than once.");
        validator.Validate(null, SecretRings.Options("k1", ("k1", null!))).FailureMessage.ShouldBe("The key 'k1' must be 32 bytes as Base64.");
    }

    [Fact]
    public void A_key_in_the_ID_field_never_reaches_the_failure()
    {
        // Arrange
        var options = SecretRings.Options(Good, (Good, "k1"));

        // Act
        var result = new SecretProtectionOptionsValidator().Validate(null, options);

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldNotContain(Good, StringComparison.Ordinal);
    }

    [Fact]
    public void A_good_ring_passes_after_every_key_has_returned_the_probe()
    {
        // Arrange
        var options = SecretRings.Options("k2", ("k2", SecretRings.Key(9)), ("k1", Good));
        var checkedKeys = 0;
        var validator = new SecretProtectionOptionsValidator(ring =>
        {
            checkedKeys = ring.Keys.Count;
            return SecretProtector.RoundTrips(ring);
        });

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Succeeded.ShouldBeTrue();
        checkedKeys.ShouldBe(2);
    }

    [Fact]
    public void A_ring_that_fails_the_round_trip_is_refused()
    {
        // Arrange
        var validator = new SecretProtectionOptionsValidator(static _ => false);

        // Act
        var result = validator.Validate(null, SecretRings.Options("k1", ("k1", Good)));

        // Assert
        result.FailureMessage.ShouldBe(SecretProtectionOptionsValidator.RoundTripFailure);
        Action missing = () => validator.Validate(null, null!);
        missing.ShouldThrow<ArgumentNullException>();
    }
}
