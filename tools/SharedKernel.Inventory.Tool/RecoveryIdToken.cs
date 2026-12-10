using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the claims of an ID token that a direct, TLS-protected token request returned and checks that they bind it to one authorization request. The signature is not verified, which OIDC Core 3.1.3.7 step 6 allows for that channel.</summary>
internal static class RecoveryIdToken
{
    /// <summary>Returns the claims when the nonce, expiry, audience, authorized party and issuer are the expected ones, and <see langword="null"/> otherwise.</summary>
    /// <param name="token">The compact token.</param>
    /// <param name="nonce">The nonce of the authorization request.</param>
    /// <param name="issuer">The issuer of the discovery document.</param>
    /// <param name="clientId">The client identifier.</param>
    /// <param name="now">The current time.</param>
    internal static JsonObject? BoundClaims(string token, string nonce, string issuer, string clientId, DateTimeOffset now)
    {
        var claims = Claims(token);
        return claims is not null && claims["nonce"]?.GetValue<string>() == nonce && claims["exp"]?.GetValue<long>() is { } exp && exp > now.ToUnixTimeSeconds() && Audience(claims, clientId)
            && claims["iss"]?.GetValue<string>() == issuer && (claims["azp"] is not { } azp || azp.GetValue<string>() == clientId)
            ? claims
            : null;
    }

    private static bool Audience(JsonObject claims, string clientId)
        => claims["aud"] switch
        {
            JsonValue value => value.TryGetValue<string>(out var single) && single == clientId,
            JsonArray { Count: 1 } list => list[0]?.GetValue<string>() == clientId,
            _ => false
        };

    private static JsonObject? Claims(string token)
    {
        var parts = token.Split('.');
        JsonObject? claims = null;
        try
        {
            claims = parts.Length == 3 ? JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(parts[1].Replace('-', '+').Replace('_', '/').PadRight((parts[1].Length + 3) / 4 * 4, '=')))) as JsonObject : null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            // A payload that is not base64 or not JSON carries no claims; claims stays null.
        }

        return claims;
    }
}
