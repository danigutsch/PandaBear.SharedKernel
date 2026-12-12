using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Tracks the ownership of a single generated resource even when the response to its creation is lost.</summary>
internal sealed class WebDavResource(WebDavClient client, Uri collection)
{
    private bool attempted;
    private bool created;

    /// <summary>Gets the unique resource below the operator's collection.</summary>
    internal Uri Address { get; } = new(collection, $"webdav-check-{Guid.NewGuid():N}.xbel");

    /// <summary>Gets the unique payload for this resource and verification run.</summary>
    internal byte[] Payload { get; } = Encoding.UTF8.GetBytes($"""<?xml version="1.0"?><xbel><title>{Guid.NewGuid():N}</title></xbel>""");

    /// <summary>Reserves the name before using it as a source or destination.</summary>
    internal async Task<bool> Reserve(CancellationToken ct)
    {
        attempted = true;
        var status = await client.Create(Address, Payload, ct).ConfigureAwait(false);
        created = WebDavClient.Written(status);
        if (status == HttpStatusCode.PreconditionFailed)
        {
            attempted = false;
        }

        return created;
    }

    /// <summary>Removes an owned resource or identifies the outcome of an interrupted reservation before deleting.</summary>
    internal async Task<bool> Clean()
    {
        try
        {
            if (!attempted)
            {
                return true;
            }

            if (!created)
            {
                var (status, matches) = await client.Read(Address, Payload, CancellationToken.None).ConfigureAwait(false);
                if (!matches)
                {
                    return status == HttpStatusCode.NotFound;
                }
            }

            return await client.Delete(Address, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error) when (OperatorHttp.NoAnswer(error, CancellationToken.None))
        {
            return false;
        }
    }
}
