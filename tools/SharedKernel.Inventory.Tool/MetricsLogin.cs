using System.Net.Http.Headers;
using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The login of a metrics store that asks for one.</summary>
/// <param name="Username">The account name.</param>
/// <param name="PasswordRef">The name of the environment variable or mapped credential that holds the password; the declaration never holds it.</param>
internal sealed record MetricsLogin(string Username, string PasswordRef)
{
    /// <summary>Reads the optional <c>login</c> section of a declaration.</summary>
    /// <param name="root">The fields of the declaration.</param>
    /// <param name="store">The address the login is sent to.</param>
    /// <exception cref="FormatException">The section is malformed, or the address would carry the password without TLS to another machine.</exception>
    public static MetricsLogin? Read(Dictionary<string, YamlValue> root, Uri store)
    {
        if (!root.TryGetValue("login", out var node))
        {
            return null;
        }

        var fields = Fields(node, "username", "passwordRef");
        if (store.Scheme != Uri.UriSchemeHttps && !store.IsLoopback)
        {
            throw new FormatException("A login needs an https address, or http only for a loopback address.");
        }

        return new(SmokeDeclaration.Identifier(fields["username"], "login.username"), SmokeDeclaration.Reference(fields["passwordRef"]));
    }

    /// <summary>Returns the header that signs a request in, or why the run must stop before it asks the store; neither for a store without a login.</summary>
    /// <param name="login">The declared login, or <see langword="null"/>.</param>
    public static (AuthenticationHeaderValue? Header, string? Refused) SignIn(MetricsLogin? login)
    {
        if (login is null)
        {
            return default;
        }

        try
        {
            return SmokeSecret.Read(SiteCustody.Read, login.PasswordRef) is { } password
                ? (new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login.Username}:{password}"))), null)
                : (null, $"UNPROVEN: the metrics store was not asked: the variable {login.PasswordRef} is not set or is a placeholder.");
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            return (null, InputFailure.Message("metrics store login", ex));
        }
    }
}
