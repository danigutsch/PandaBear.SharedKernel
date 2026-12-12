using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>Asks the WebDAV endpoint, independently of the app-token service, whether a credential authenticates.</summary>
/// <param name="http">The non-redirecting client.</param>
/// <param name="timeout">The deadline of each request.</param>
internal sealed class OpenCloudTokenVerifier(HttpClient http, TimeSpan timeout)
{
    /// <summary>Sends a depth-zero PROPFIND with the credential and reports whether the answer is the expected status.</summary>
    internal async Task<bool> Check(Uri collection, AuthenticationHeaderValue credential, HttpStatusCode expected, CancellationToken ct)
    {
        try
        {
            return await new WebDavClient(http, timeout, credential).Probe(collection, expected, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (OperatorHttp.NoAnswer(ex, ct))
        {
            return false;
        }
    }
}
