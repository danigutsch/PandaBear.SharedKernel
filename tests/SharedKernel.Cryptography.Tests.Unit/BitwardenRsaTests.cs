using System.Security.Cryptography;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves the type 4 string: RSA-2048 with OAEP and SHA-1, wrap and unwrap, and refusal of anything else.</summary>
public sealed class BitwardenRsaTests
{
    [Fact]
    public async Task A_wrapped_key_unwraps_and_uses_oaep_with_sha_1()
    {
        // Arrange
        BitwardenRsa.Generate(out var publicKey, out var privateKey);

        // Act
        {
            var payload = CryptographyVectors.Repeat(0x42, 64);
            var wrapped = BitwardenRsa.Wrap(payload, publicKey);
            wrapped.ShouldStartWith("4.", StringComparison.Ordinal);
            wrapped.ShouldNotBe(BitwardenRsa.Wrap(payload, publicKey));
            BitwardenRsa.Unwrap(wrapped, privateKey).ShouldBe(payload);
            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(privateKey, out _);
            rsa.KeySize.ShouldBe(2048);
            rsa.Decrypt(Convert.FromBase64String(wrapped[2..]), RSAEncryptionPadding.OaepSHA1).ShouldBe(payload);
            Func<Task> sha256 = () =>
            {
                rsa.Decrypt(Convert.FromBase64String(wrapped[2..]), RSAEncryptionPadding.OaepSHA256);
                return Task.CompletedTask;
            };
            await sha256.ShouldThrowAssignableTo<CryptographicException>();
        }
    }

    [Fact]
    public void The_exported_public_key_is_a_subjectpublickeyinfo_and_the_private_key_a_pkcs8_document()
    {
        // Arrange
        BitwardenRsa.Generate(out var publicKey, out var privateKey);
        using var rsa = RSA.Create();

        // Act
        rsa.ImportSubjectPublicKeyInfo(publicKey, out var publicRead);

        // Assert
        publicRead.ShouldBe(publicKey.Length);
        rsa.ImportPkcs8PrivateKey(privateKey, out var privateRead);
        privateRead.ShouldBe(privateKey.Length);
    }

    [Fact]
    public void Another_key_a_wrong_prefix_and_malformed_text_are_refused_with_the_same_message()
    {
        // Arrange
        BitwardenRsa.Generate(out var publicKey, out _);
        BitwardenRsa.Generate(out _, out var otherPrivate);

        // Act
        var wrapped = BitwardenRsa.Wrap(new byte[64], publicKey);

        // Assert
        foreach (var candidate in new[] { wrapped, "3." + wrapped[2..], wrapped[2..], "4.", "4.!!!", string.Empty, "4." + Convert.ToBase64String(new byte[10]) })
        {
            Action open = () => BitwardenRsa.Unwrap(candidate, otherPrivate);
            open.ShouldThrow<CryptographicException>().Message.ShouldBe("The encrypted value could not be verified.");
        }
    }

    [Fact]
    public void A_public_key_that_is_not_rsa_2048_or_not_a_key_is_refused()
    {
        // Arrange
        using var small = RSA.Create(1024);

        // Act
        Action weak = () => BitwardenRsa.Wrap(new byte[8], small.ExportSubjectPublicKeyInfo());

        // Assert
        weak.ShouldThrow<CryptographicException>();
        Action junk = () => BitwardenRsa.Wrap(new byte[8], new byte[20]);
        junk.ShouldThrow<CryptographicException>();
    }

    [Fact]
    public void The_public_key_of_a_private_key_is_the_one_that_was_generated_with_it()
    {
        // Act
        BitwardenRsa.Generate(out var publicKey, out var privateKey);

        // Assert
        BitwardenRsa.PublicKeyOf(privateKey).ShouldBe(publicKey);
        BitwardenRsa.Generate(out var otherPublic, out _);
        BitwardenRsa.PublicKeyOf(privateKey).ShouldNotBe(otherPublic);
    }

    [Fact]
    public void A_weak_public_key_is_refused_with_a_message_that_names_the_requirement()
    {
        // Arrange
        using var small = RSA.Create(1024);

        // Act
        Action weak = () => BitwardenRsa.Wrap(new byte[8], small.ExportSubjectPublicKeyInfo());

        // Assert
        weak.ShouldThrow<CryptographicException>().Message.ShouldBe("The public key is not an RSA-2048 key.");
    }
}
