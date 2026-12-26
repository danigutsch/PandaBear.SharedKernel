using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// Sends the problems of a <see cref="WslHealthCheck"/> to an HTTPS address. It follows no redirect, so the secret reaches only that address, and
/// no message names the address, the secret, or the answer.
/// </summary>
public sealed class WslHealthNotifier
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    private readonly WslHealthRecipient _recipient;
    private readonly HttpMessageHandler? _handler;

    /// <summary>Creates the notifier.</summary>
    /// <param name="recipient">The address and its secret.</param>
    /// <param name="handler">
    /// Optional. Sends the request; the caller disposes it. Without it the certificate of the server is also checked for a revocation, and no
    /// cookie is kept.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="recipient"/> is <see langword="null"/>.</exception>
    public WslHealthNotifier(WslHealthRecipient recipient, HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        _recipient = recipient;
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
        using HttpRequestMessage request = new(HttpMethod.Post, _recipient.Address) { Content = new StringContent(string.Join('\n', problems), Encoding.UTF8, "text/plain") };
        request.Headers.Authorization = _recipient.Authorization;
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
