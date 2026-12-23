using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.GitHubApp;

/// <summary>Builds the RS256 JSON Web Token that authenticates a GitHub App.</summary>
internal static class AppJwt
{
    /// <summary>How far before the current time the token is issued.</summary>
    internal const int ClockDriftSeconds = 60;
    /// <summary>How long after the current time the token expires.</summary>
    internal const int LifetimeSeconds = 540;

    /// <summary>
    /// Creates a token issued <see cref="ClockDriftSeconds"/> before <paramref name="now"/>, which tolerates a slow clock, and
    /// valid for <see cref="LifetimeSeconds"/> after it: inside the ten minutes that GitHub allows.
    /// </summary>
    internal static string Create(RSA key, long appId, DateTimeOffset now)
    {
        var seconds = now.ToUnixTimeSeconds();
        var payload = string.Create(CultureInfo.InvariantCulture, $$"""{"iat":{{seconds - ClockDriftSeconds}},"exp":{{seconds + LifetimeSeconds}},"iss":"{{appId}}"}""");
        var unsigned = Encode("""{"alg":"RS256","typ":"JWT"}""") + "." + Encode(payload);
        var signature = key.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return unsigned + "." + Base64Url.EncodeToString(signature);
    }

    private static string Encode(string value) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(value));
}
