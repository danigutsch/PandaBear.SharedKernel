using System.Net.Http.Headers;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// The HTTPS address that gets the problems of a <see cref="WslHealthCheck"/>, and the secret for it. Both can be as confidential as a password,
/// so no message has them.
/// </summary>
public sealed class WslHealthRecipient
{
    private const int MaxSecretLength = 1024;

    private WslHealthRecipient(Uri address, AuthenticationHeaderValue authorization)
    {
        Address = address;
        Authorization = authorization;
    }

    /// <summary>Gets the address.</summary>
    internal Uri Address { get; }

    /// <summary>Gets the authentication of the request.</summary>
    internal AuthenticationHeaderValue Authorization { get; }

    /// <summary>
    /// Reads a JSON object with <c>address</c>, <c>user</c>, and exactly one of <c>password</c> and <c>token</c>. A password is sent with the
    /// user by basic authentication, and a token as a bearer token.
    /// </summary>
    /// <param name="json">The UTF-8 document. Its <c>address</c> and <c>user</c> take the place of the declared ones.</param>
    /// <param name="declaration">The declaration, whose <c>notifyAddress</c> and <c>notifyUser</c> are used when the document has none.</param>
    /// <returns>The recipient.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="declaration"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    /// <exception cref="InvalidOperationException">The document is not valid, or there is no address. The message quotes nothing of it.</exception>
    public static WslHealthRecipient ParseDocument(ReadOnlySpan<byte> json, WslHealthDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        var document = ProtectedDocument.Read(json, "the notification", WorkstationJsonContext.Default.WslHealthRecipientDocument);
        var address = document.Address ?? declaration.NotifyAddress;
        var user = document.User ?? declaration.NotifyUser;
        var problem = address is null
            ? "needs an address, because the settings have no wsl.health.notifyAddress."
            : AddressProblem(document) ?? SecretProblem(document, user);
        return problem is null
            ? new WslHealthRecipient(new Uri(address!, UriKind.Absolute), Authenticate(document, user))
            : throw new InvalidOperationException($"The document of the notification {problem}");
    }

    private static string? AddressProblem(WslHealthRecipientDocument document) =>
        document.Address is { } address && WslHealthDeclaration.AddressProblem(address) is { } problem ? $"has an address that {problem}"
        : document.User is { } user && !WslHealthDeclaration.IsUser(user) ? $"has a user that {WslHealthDeclaration.UserRule}"
        : null;

    private static string? SecretProblem(WslHealthRecipientDocument document, string? user) => (document.Password, document.Token) switch
    {
        (null, null) or (not null, not null) => "must have either a password or a token.",
        (not null, _) when user is null => "has a password and needs a user.",
        (_, not null) when user is not null => "has a token, so neither it nor the settings may name a user.",
        var (password, token) when !IsSecret(password ?? token!) => "must have a secret of 1 to 1024 visible ASCII characters without spaces.",
        _ => null,
    };

    private static bool IsSecret(string value) => value.Length is > 0 and <= MaxSecretLength && value.All(static character => character is > ' ' and <= '~');

    private static AuthenticationHeaderValue Authenticate(WslHealthRecipientDocument document, string? user) => document.Token is { } token
        ? new AuthenticationHeaderValue("Bearer", token)
        : new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{user}:{document.Password}")));
}
