using System.Text;
using System.Text.Json;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests;

/// <summary>Verifies the stored Git blob through the running Forgejo API.</summary>
internal static class ForgejoRepository
{
    /// <summary>Reads the authenticated repository blob identifier and checks its contents.</summary>
    internal static async Task<string> ReadBlob(HttpClient client, CancellationToken ct)
    {
        using var result = JsonDocument.Parse(await client.GetStringAsync(new Uri("/api/v1/repos/example-owner/backup-check/contents/README.md", UriKind.Relative), ct));
        var blob = result.RootElement.GetProperty("sha").GetString().ShouldNotBeNull();
        blob.ShouldMatch("^[0-9a-f]{40,64}$");
        var content = Convert.FromBase64String(result.RootElement.GetProperty("content").GetString().ShouldNotBeNull());
        Encoding.UTF8.GetString(content).ShouldContain("backup-check", StringComparison.Ordinal);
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
