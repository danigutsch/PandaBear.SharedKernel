using System.IO.Pipes;
using System.Net;
using System.Security.Principal;

namespace SharedKernel.Workstation;

/// <summary>Asks a container engine behind a named pipe whether it is there, with the <c>/_ping</c> of the Docker API.</summary>
internal static class EnginePing
{
    private const int MaxAnswer = 4096;
    private static readonly Uri Address = new("http://localhost/_ping");

    /// <summary>Reports whether the engine answers the request with <c>OK</c>.</summary>
    /// <param name="pipe">The name of the pipe.</param>
    /// <param name="limit">How long the engine may take.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public static async Task<bool> Answers(string pipe, TimeSpan limit, CancellationToken cancellationToken)
    {
        using SocketsHttpHandler handler = new()
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectCallback = async (_, token) =>
            {
                // WHY: A program that took the name of the pipe must not be able to act as the account.
                NamedPipeClientStream stream = new(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
                try
                {
                    await stream.ConnectAsync(token).ConfigureAwait(false);
                    return stream;
                }
                catch
                {
                    await stream.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            },
        };
        using HttpClient client = new(handler) { Timeout = limit, MaxResponseContentBufferSize = MaxAnswer };
        try
        {
            using var response = await client.GetAsync(Address, cancellationToken).ConfigureAwait(false);
            var answer = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return response.StatusCode == HttpStatusCode.OK && answer.Trim() == "OK";
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // WHY: The client reports the end of its time limit as a cancellation.
            return false;
        }
    }
}
