using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class AppJwtTests
{
    [Fact]
    public void Token_claims_allow_clock_drift_and_stay_inside_the_ten_minute_limit()
    {
        // Arrange
        using var key = GitHubAppKey.Parse(TestKeys.PrivatePem);
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        // Act
        var parts = AppJwt.Create(key, "12345", now).Split('.');

        // Assert
        parts.Length.ShouldBe(3);
        Encoding.UTF8.GetString(Base64Url.DecodeFromChars(parts[0])).ShouldBe("""{"alg":"RS256","typ":"JWT"}""");
        using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
        claims.RootElement.GetProperty("iat").GetInt64().ShouldBe(1_800_000_000 - 60);
        claims.RootElement.GetProperty("exp").GetInt64().ShouldBe(1_800_000_000 + 540);
        claims.RootElement.GetProperty("iss").GetString().ShouldBe("12345");
    }

    [Fact]
    public void Token_signature_verifies_with_the_public_key()
    {
        // Arrange
        using var key = GitHubAppKey.Parse(TestKeys.PrivatePem);
        using var publicKey = TestKeys.PublicKey;
        var parts = AppJwt.Create(key, "1", DateTimeOffset.UnixEpoch).Split('.');

        // Act
        var valid = publicKey.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Base64Url.DecodeFromChars(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        // Assert
        valid.ShouldBeTrue();
    }
}
