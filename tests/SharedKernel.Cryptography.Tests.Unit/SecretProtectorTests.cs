using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves the purpose-bound AES-256-GCM protector: round trips, the pinned payload layout, one refusal for every unreadable payload, and key rotation.</summary>
public sealed class SecretProtectorTests
{
    private const string PinnedPayload = "02026b310101010101010101010101011783ea00a57d0c393601378c5930bb3bb8a305";

    [Fact]
    public void Bytes_and_text_round_trip_including_empty_and_non_ascii_values()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var texts = new[] { string.Empty, "a", "a value longer than one sixteen byte block", "äß\U0001F510" };

        // Act
        var read = texts.Select(text => protector.UnprotectText(protector.ProtectText(text))).ToArray();

        // Assert
        read.ShouldBe(texts);
        protector.Unprotect(protector.Protect([0, 255, 1])).ShouldBe([0, 255, 1]);
    }

    [Fact]
    public void A_fixed_key_and_nonce_give_the_documented_bytes()
    {
        // Arrange
        var options = Options.Create(SecretRings.Options(SecretRings.Old, (SecretRings.Old, SecretRings.Key(7))));
        using var provider = new SecretProtectorProvider(options, static nonce => nonce.Fill(1));
        var header = new byte[] { 2, 2, (byte)'k', (byte)'1' };
        var nonce = CryptographyVectors.Repeat(1, 12);
        var cipher = new byte[3];
        var tag = new byte[16];
        using var aes = new AesGcm(CryptographyVectors.Repeat(7, 32), 16);
        aes.Encrypt(nonce, "abc"u8, cipher, tag, [.. header, .. Encoding.UTF8.GetBytes(SecretRings.Purpose)]);

        // Act
        var payload = provider.CreateProtector(SecretRings.Purpose).Protect("abc"u8);

        // Assert
        payload.ShouldBe([.. header, .. nonce, .. cipher, .. tag]);
        Convert.ToHexStringLower(payload).ShouldBe(PinnedPayload);
    }

    [Fact]
    public void The_pinned_payload_is_read_in_binary_and_in_text_form()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var payload = Convert.FromHexString(PinnedPayload);

        // Act
        var text = protector.UnprotectText(Convert.ToBase64String(payload));

        // Assert
        text.ShouldBe("abc");
        protector.Unprotect(payload).ShouldBe("abc"u8.ToArray());
    }

    [Fact]
    public void A_payload_starts_with_version_two_so_that_a_layout_that_starts_with_one_is_told_apart()
    {
        // Arrange
        using var provider = SecretRings.Provider("a-key.id_of-thirty-two-character", ("a-key.id_of-thirty-two-character", SecretRings.Key(7)));
        using var shortest = SecretRings.Provider("k", ("k", SecretRings.Key(7)));

        // Act
        var longText = provider.CreateProtector(SecretRings.Purpose).ProtectText("abc");
        var shortText = shortest.CreateProtector(SecretRings.Purpose).ProtectText("abc");

        // Assert
        Convert.FromBase64String(longText)[0].ShouldBe((byte)2);
        longText.ShouldStartWith("Ai", StringComparison.Ordinal);
        shortText.ShouldStartWith("Ag", StringComparison.Ordinal);
        Convert.ToBase64String([1, 0, 0]).ShouldStartWith("AQ", StringComparison.Ordinal);
        Convert.ToBase64String([1, 255, 0]).ShouldStartWith("Af", StringComparison.Ordinal);
    }

    [Fact]
    public void Each_protection_uses_a_fresh_nonce_and_adds_the_header_the_nonce_and_the_tag()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);

        // Act
        var first = protector.Protect("abc"u8);
        var second = protector.Protect("abc"u8);

        // Assert
        first.Length.ShouldBe(2 + 2 + 12 + 3 + 16);
        first.AsSpan(4, 12).SequenceEqual(second.AsSpan(4, 12)).ShouldBeFalse();
        first.AsSpan(16).SequenceEqual(second.AsSpan(16)).ShouldBeFalse();
    }

    [Fact]
    public void A_value_protected_for_one_purpose_is_refused_for_another()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var payload = provider.CreateProtector(SecretRings.Purpose).Protect("abc"u8);
        var other = provider.CreateProtector(SecretRings.Purpose + "2");

        // Act
        Action read = () => other.Unprotect(payload);

        // Assert
        read.ShouldBeRefused();
    }

    [Fact]
    public void Every_single_bit_flip_in_the_version_the_key_ID_the_nonce_the_ciphertext_or_the_tag_is_refused()
    {
        // Arrange
        using var provider = SecretRings.AfterRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var payload = protector.Protect("a secret"u8);
        var refused = 0;

        // Act
        for (var bit = 0; bit < payload.Length * 8; bit++)
        {
            var tampered = (byte[])payload.Clone();
            tampered[bit / 8] ^= (byte)(1 << (bit % 8));
            Action read = () => protector.Unprotect(tampered);
            read.ShouldBeRefused();
            refused++;
        }

        // Assert
        refused.ShouldBe((1 + 1 + 2 + 12 + 8 + 16) * 8);
    }

    [Fact]
    public void Every_truncation_and_an_appended_byte_are_refused()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var payload = protector.Protect("a secret"u8);
        var refused = 0;

        // Act
        for (var length = 0; length < payload.Length; length++)
        {
            var truncated = payload[..length];
            Action read = () => protector.Unprotect(truncated);
            read.ShouldBeRefused();
            refused++;
        }

        // Assert
        refused.ShouldBe(payload.Length);
        Action longer = () => protector.Unprotect([.. payload, 0]);
        longer.ShouldBeRefused();
    }

    [Fact]
    public void A_payload_that_names_a_key_outside_the_ring_is_refused()
    {
        // Arrange
        using var before = SecretRings.BeforeRotation();
        using var retired = SecretRings.AfterRetirement();
        var payload = before.CreateProtector(SecretRings.Purpose).Protect("abc"u8);
        var protector = retired.CreateProtector(SecretRings.Purpose);

        // Act
        Action read = () => protector.Unprotect(payload);

        // Assert
        read.ShouldBeRefused();
        Action inspect = () => protector.UsesCurrentKey(payload);
        inspect.ShouldBeRefused();
    }

    [Fact]
    public void A_key_with_the_right_ID_and_other_bytes_is_refused()
    {
        // Arrange
        using var before = SecretRings.BeforeRotation();
        using var replaced = SecretRings.Provider(SecretRings.Old, (SecretRings.Old, SecretRings.Key(8)));
        var payload = before.CreateProtector(SecretRings.Purpose).Protect("abc"u8);

        // Act
        Action read = () => replaced.CreateProtector(SecretRings.Purpose).Unprotect(payload);

        // Assert
        read.ShouldBeRefused();
    }

    [Fact]
    public void An_altered_value_that_names_the_current_key_passes_the_header_check_and_is_refused_when_read_or_protected_again()
    {
        // Arrange
        using var provider = SecretRings.AfterRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var altered = protector.Protect("abc"u8);
        altered[^1] ^= 1;

        // Act
        var namesCurrentKey = protector.UsesCurrentKey(altered);

        // Assert
        namesCurrentKey.ShouldBeTrue("the check reads the key ID in the header and never authenticates the value");
        protector.UsesCurrentKey(Convert.ToBase64String(altered)).ShouldBeTrue("the text form reads the same header");
        Action read = () => protector.Unprotect(altered);
        read.ShouldBeRefused();
        Action renew = () => protector.Reprotect(altered);
        renew.ShouldBeRefused();
    }

    [Fact]
    public void A_value_under_another_key_with_the_current_ID_passes_the_header_check_and_is_refused_when_read()
    {
        // Arrange
        using var before = SecretRings.BeforeRotation();
        using var replaced = SecretRings.Provider(SecretRings.Old, (SecretRings.Old, SecretRings.Key(8)));
        var payload = before.CreateProtector(SecretRings.Purpose).Protect("abc"u8);
        var protector = replaced.CreateProtector(SecretRings.Purpose);

        // Act
        var namesCurrentKey = protector.UsesCurrentKey(payload);

        // Assert
        namesCurrentKey.ShouldBeTrue("the check compares the key ID, not the key");
        Action read = () => protector.Unprotect(payload);
        read.ShouldBeRefused();
    }

    [Fact]
    public void A_value_for_another_purpose_passes_the_header_check_and_is_refused_when_read()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var payload = provider.CreateProtector(SecretRings.Purpose).Protect("abc"u8);
        var other = provider.CreateProtector(SecretRings.Purpose + "2");

        // Act
        var namesCurrentKey = other.UsesCurrentKey(payload);

        // Assert
        namesCurrentKey.ShouldBeTrue("the header holds no purpose");
        Action read = () => other.Unprotect(payload);
        read.ShouldBeRefused();
    }

    [Fact]
    public void After_a_rotation_old_values_are_read_and_new_values_use_the_current_key()
    {
        // Arrange
        using var before = SecretRings.BeforeRotation();
        using var after = SecretRings.AfterRotation();
        var old = before.CreateProtector(SecretRings.Purpose).Protect("abc"u8);
        var protector = after.CreateProtector(SecretRings.Purpose);

        // Act
        var current = protector.Protect("abc"u8);

        // Assert
        protector.Unprotect(old).ShouldBe("abc"u8.ToArray());
        protector.UsesCurrentKey(old).ShouldBeFalse();
        protector.UsesCurrentKey(current).ShouldBeTrue();
        current.AsSpan(2, 2).SequenceEqual("k2"u8).ShouldBeTrue();
    }

    [Fact]
    public void A_reprotected_value_is_read_once_the_old_key_has_left_the_ring()
    {
        // Arrange
        using var before = SecretRings.BeforeRotation();
        using var after = SecretRings.AfterRotation();
        using var retired = SecretRings.AfterRetirement();
        var old = before.CreateProtector(SecretRings.Purpose).ProtectText("abc");
        var protector = after.CreateProtector(SecretRings.Purpose);

        // Act
        var current = protector.ReprotectText(old);

        // Assert
        protector.UsesCurrentKey(old).ShouldBeFalse();
        protector.UsesCurrentKey(current).ShouldBeTrue();
        retired.CreateProtector(SecretRings.Purpose).UnprotectText(current).ShouldBe("abc");
        protector.Unprotect(protector.Reprotect(Convert.FromBase64String(old))).ShouldBe("abc"u8.ToArray());
    }

    [Theory]
    [InlineData("not base64 !")]
    [InlineData("")]
    [InlineData("AQID")]
    public void Text_that_is_not_a_payload_is_refused(string text)
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);

        // Act
        Action read = () => protector.UnprotectText(text);

        // Assert
        read.ShouldBeRefused();
        Action inspect = () => protector.UsesCurrentKey(text);
        inspect.ShouldBeRefused();
        Action renew = () => protector.ReprotectText(text);
        renew.ShouldBeRefused();
    }

    [Fact]
    public void Protected_bytes_that_are_not_utf8_are_refused_as_text()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var payload = Convert.ToBase64String(protector.Protect([0xFF, 0xFE]));

        // Act
        Action read = () => protector.UnprotectText(payload);

        // Assert
        read.ShouldBeRefused();
    }

    [Fact]
    public void The_refusal_is_a_cryptographic_exception_that_carries_a_given_message_and_cause()
    {
        // Arrange
        var cause = new InvalidOperationException("cause");

        // Act
        var refusal = new SecretProtectionException("message", cause);

        // Assert
        refusal.ShouldBeAssignableTo<CryptographicException>();
        refusal.Message.ShouldBe("message");
        refusal.InnerException.ShouldBeSameAs(cause);
        new SecretProtectionException("other").Message.ShouldBe("other");
        new SecretProtectionException().Message.ShouldBe(SecretProtectionException.Refusal);
    }

    [Fact]
    public void Missing_arguments_are_refused_before_anything_is_protected()
    {
        // Arrange
        using var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);

        // Act
        Action blank = () => provider.CreateProtector(" ");

        // Assert
        blank.ShouldThrow<ArgumentException>();
        Action text = () => protector.ProtectText(null!);
        text.ShouldThrow<ArgumentNullException>();
        Action payload = () => protector.UnprotectText(null!);
        payload.ShouldThrow<ArgumentNullException>();
        Action options = () => _ = new SecretProtectorProvider(null!);
        options.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void A_disposed_provider_clears_its_keys_and_refuses_to_protect_or_unprotect()
    {
        // Arrange
        var provider = SecretRings.BeforeRotation();
        var protector = provider.CreateProtector(SecretRings.Purpose);
        var payload = protector.Protect("abc"u8);

        // Act
        provider.Dispose();

        // Assert
        Action protect = () => protector.Protect("abc"u8);
        protect.ShouldThrow<ObjectDisposedException>();
        Action read = () => protector.Unprotect(payload);
        read.ShouldThrow<ObjectDisposedException>();
    }
}
