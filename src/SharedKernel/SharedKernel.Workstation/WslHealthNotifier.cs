using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// Sends the problems of a <see cref="WslHealthCheck"/> to the declared HTTPS address. It follows no redirect, so the secret reaches only that
/// address, and no message names the address, the secret, or the answer.
/// </summary>
public sealed class WslHealthNotifier
{
    private const int MaxSecretLength = 1024;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    private readonly Uri _address;
    private readonly AuthenticationHeaderValue _authorization;
    private readonly HttpMessageHandler? _handler;

    /// <summary>Creates the notifier and checks the secret, so that a wrong one is found while the distribution is still healthy.</summary>
    /// <param name="declaration">The conditions, with the address.</param>
    /// <param name="secret">
    /// 1 to 1024 visible ASCII characters: the password of the declared user, or a bearer token without a declared user. One line end after it is
    /// ignored.
    /// </param>
    /// <param name="handler">
    /// Optional. Sends the request; the caller disposes it. Without it the certificate of the server is also checked for a revocation, and no
    /// cookie is kept.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid or has no address.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="secret"/> is not valid.</exception>
    public WslHealthNotifier(WslHealthDeclaration declaration, string secret, HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(secret);
        DeclarationRules.ThrowIfInvalid(declaration.Problem ?? (declaration.NotifyAddress is null ? "notifyAddress is missing." : null), nameof(declaration));
        var value = secret is [.., '\n'] ? secret[..^1].TrimEnd('\r') : secret;
        if (value.Length is 0 or > MaxSecretLength || value.Any(static character => character is <= ' ' or > '~'))
        {
            throw new InvalidOperationException("The secret of the notification must have 1 to 1024 visible ASCII characters without spaces.");
        }

        _address = new Uri(declaration.NotifyAddress!, UriKind.Absolute);
        _authorization = declaration.NotifyUser is { } user
            ? new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{user}:{value}")))
            : new AuthenticationHeaderValue("Bearer", value);
        _handler = handler;
    }

    /// <summary>Sends the problems, one in each line, within 15 seconds.</summary>
    /// <param name="problems">The problems, at least one.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the server accepted the text.</returns>
    /// <exception cref="ArgumentException"><paramref name="problems"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="InvalidOperationException">The server did not accept the text.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task Send(IReadOnlyList<string> problems, CancellationToken cancellationToken)
    {
        if (problems is not { Count: > 0 })
        {
            throw new ArgumentException("There must be a problem to send.", nameof(problems));
        }

        using var owned = _handler is null ? CreateHandler() : null;
        using HttpClient client = new(_handler ?? owned!, disposeHandler: false) { Timeout = Limit };
        using HttpRequestMessage request = new(HttpMethod.Post, _address) { Content = new StringContent(string.Join('\n', problems), Encoding.UTF8, "text/plain") };
        request.Headers.Authorization = _authorization;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The notification was refused with status {(int)response.StatusCode}."));
            }
        }
        catch (HttpRequestException exception)
        {
            // WHY: The message of the exception can name the address, whose path can be as secret as a password.
            throw new InvalidOperationException($"The notification could not be sent ({exception.HttpRequestError}).");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("The notification was not accepted within 15 seconds.");
        }
    }

    /// <summary>Creates the handler of a request without redirects, cookies, or trust in a revoked certificate.</summary>
    internal static SocketsHttpHandler CreateHandler()
    {
        SocketsHttpHandler handler = new() { AllowAutoRedirect = false, UseCookies = false };
        handler.SslOptions.CertificateRevocationCheckMode = X509RevocationMode.Online;
        return handler;
    }
}
