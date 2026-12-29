using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.GitHubApp;

/// <summary>Builds the RS256 JSON Web Token that authenticates a GitHub App.</summary>
internal static class AppJwt
{
    /// <summary>How far before the current time the token is issued.</summary>
    public const int ClockDriftSeconds = 60;
    /// <summary>How long after the current time the token expires.</summary>
    public const int LifetimeSeconds = 540;

    /// <summary>
    /// Creates a token issued <see cref="ClockDriftSeconds"/> before <paramref name="now"/>, which tolerates a slow clock, and
    /// valid for <see cref="LifetimeSeconds"/> after it: inside the ten minutes that GitHub allows.
    /// </summary>
    /// <param name="key">The private key of the App.</param>
    /// <param name="issuer">The App id or the client id, which has no character that JSON escapes.</param>
    /// <param name="now">The current time.</param>
    public static string Create(RSA key, string issuer, DateTimeOffset now)
    {
        var seconds = now.ToUnixTimeSeconds();
        var payload = string.Create(CultureInfo.InvariantCulture, $$"""{"iat":{{seconds - ClockDriftSeconds}},"exp":{{seconds + LifetimeSeconds}},"iss":"{{issuer}}"}""");
        var unsigned = Encode("""{"alg":"RS256","typ":"JWT"}""") + "." + Encode(payload);
        var signature = key.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return unsigned + "." + Base64Url.EncodeToString(signature);
    }

    private static string Encode(string value) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(value));
}
