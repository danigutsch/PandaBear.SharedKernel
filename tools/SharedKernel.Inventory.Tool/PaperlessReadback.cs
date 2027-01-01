using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.BuildingBlocks;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks an original's bytes through the application's protected download, with an independent size and digest.</summary>
internal static class PaperlessReadback
{
    /// <summary>Requires an anonymous challenge and streams the exact original for the declared read credential.</summary>
    public static async Task<Result> Check(HttpClient client, PaperlessService service, SecretBytes secret, CancellationToken ct)
    {
        var receipt = service.Library.Readback;
        if (receipt.Username is not { } reader)
        {
            return Result.Error("The declaration names no readback.user: the ordinary account that owns the document-read token.");
        }

        var uri = new Uri(service.ExternalUrl, string.Create(CultureInfo.InvariantCulture, $"/api/documents/{receipt.DocumentId}/download/?original=true"));
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            using var challenge = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (challenge.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
            {
                return Result.Conflict("The document endpoint did not require a credential.");
            }

            var credential = secret.RevealUtf8();
            if (credential.Length != 40 || !credential.All(char.IsAsciiHexDigit))
            {
                return Result.Error("The supplied document-read token is invalid.");
            }

            using var identity = new HttpRequestMessage(HttpMethod.Get, new Uri(service.ExternalUrl, "/api/ui_settings/"));
            identity.Headers.Authorization = new AuthenticationHeaderValue("Token", credential);
            using var identified = await client.SendAsync(identity, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (identified.StatusCode == HttpStatusCode.Forbidden)
            {
                return Result.Forbidden($"Refused: Paperless account '{reader}' cannot read /api/ui_settings/, which needs the view_uisettings permission; the tool uses it to prove the account is ordinary. Nothing was read.");
            }

            if (identified.StatusCode != HttpStatusCode.OK)
            {
                return Result.Error("The document-read token was not accepted.");
            }

            var answer = await JsonNode.ParseAsync(await identified.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false), cancellationToken: timeout.Token).ConfigureAwait(false);
            if (PaperlessCaller.Refusal(answer, reader) is { } refusal)
            {
                return Result.Forbidden(refusal);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Token", credential);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK || (response.Content.Headers.ContentLength is { } size && size != receipt.OriginalBytes))
            {
                return Result.Conflict("The protected original was unavailable or its length differed.");
            }

            var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using (source.ConfigureAwait(false))
            {
                return await Matches(source, receipt, timeout.Token).ConfigureAwait(false) ? Result.Ok() : Result.Conflict("The protected original disagreed with the retained receipt.");
            }
        }
        catch (Exception exception) when (exception.ShouldHandleAsFailure(ct) && exception is HttpRequestException or IOException or OperationCanceledException or JsonException or InvalidDataException)
        {
            return Result.Error("The protected original could not be verified.");
        }
    }

    private static async Task<bool> Matches(Stream source, PaperlessReceipt receipt, CancellationToken ct)
    {
        var buffer = new byte[32768];
        long length = 0;
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            length += read;
            if (length > receipt.OriginalBytes)
            {
                return false;
            }

            digest.AppendData(buffer.AsSpan(0, read));
        }

        return length == receipt.OriginalBytes && Convert.ToHexStringLower(digest.GetHashAndReset()) == receipt.OriginalSha256;
    }
}
