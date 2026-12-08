using System.Text;
using System.Text.Json;

namespace SharedKernel.Aspire.Hosting.Forgejo.Testing;

/// <summary>Verifies the stored Git blob through the running Forgejo API.</summary>
internal static class ForgejoRepository
{
    /// <summary>Reads the authenticated repository blob identifier and checks its contents.</summary>
    internal static async Task<string> ReadBlob(HttpClient client, CancellationToken ct)
    {
        using var repository = JsonDocument.Parse(await client.GetStringAsync(new Uri("/api/v1/repos/example-owner/backup-check", UriKind.Relative), ct));
        if (!repository.RootElement.GetProperty("private").GetBoolean()
            || repository.RootElement.GetProperty("clone_url").GetString() != "https://forgejo.example.test/example-owner/backup-check.git")
        {
            throw new InvalidDataException("The private repository did not advertise its configured public clone URL.");
        }

        using var result = JsonDocument.Parse(await client.GetStringAsync(new Uri("/api/v1/repos/example-owner/backup-check/contents/README.md", UriKind.Relative), ct));
        var blob = result.RootElement.GetProperty("sha").GetString();
        var encoded = result.RootElement.GetProperty("content").GetString();
        if (blob is not { Length: 40 or 64 } || !blob.All(char.IsAsciiHexDigitLower) || encoded is null
            || !Encoding.UTF8.GetString(Convert.FromBase64String(encoded)).Contains("backup-check", StringComparison.Ordinal))
        {
            throw new InvalidDataException("The private repository did not return the expected Git blob.");
        }

        return blob;
    }

    /// <summary>Waits for the HTTP listener after a container restart.</summary>
    internal static async Task WaitForApi(HttpClient client, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                using var ready = await client.GetAsync(new Uri("/api/healthz", UriKind.Relative), ct);
                if (ready.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Restart temporarily closes the listening socket.
            }
        }
    }
}
