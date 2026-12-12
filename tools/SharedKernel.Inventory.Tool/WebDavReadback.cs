using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exercises a DAV client's staged write, replacement, byte readback and independent cleanup.</summary>
internal static class WebDavReadback
{
    /// <summary>Runs a complete transaction and cleans both owned resources, including after cancellation.</summary>
    internal static async Task<string?> Verify(WebDavClient client, Uri collection, CancellationToken ct)
    {
        var target = new WebDavResource(client, collection);
        var staged = new WebDavResource(client, collection);
        string? failure;
        var clean = true;
        try
        {
            failure = await Transfer(client, collection, target, staged, ct).ConfigureAwait(false);
        }
        catch (Exception error) when (OperatorHttp.NoAnswer(error, ct))
        {
            failure = "The DAV exchange was interrupted or timed out.";
        }
        finally
        {
            clean = await staged.Clean().ConfigureAwait(false);
            clean &= await target.Clean().ConfigureAwait(false);
        }

        return clean ? failure : $"{failure} Cleanup could not verify removal of the generated resources.".TrimStart();
    }

    private static async Task<string?> Transfer(WebDavClient client, Uri collection, WebDavResource target, WebDavResource staged, CancellationToken ct)
    {
        if (!await client.Probe(collection, HttpStatusCode.MultiStatus, ct).ConfigureAwait(false))
        {
            return "Authenticated PROPFIND did not return 207.";
        }

        if (!await target.Reserve(ct).ConfigureAwait(false) || !await staged.Reserve(ct).ConfigureAwait(false))
        {
            return "Conditional PUT did not reserve both generated resources.";
        }

        if (!await client.Move(staged.Address, target.Address, ct).ConfigureAwait(false)
            && (!await client.Delete(target.Address, ct).ConfigureAwait(false) || !await client.Move(staged.Address, target.Address, ct).ConfigureAwait(false)))
        {
            return "MOVE did not replace the target after a delete and retry.";
        }

        var (_, matches) = await client.Read(target.Address, staged.Payload, ct).ConfigureAwait(false);
        return matches ? null : "GET did not return the exact bytes just written.";
    }
}
