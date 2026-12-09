namespace SharedKernel.Inventory.Tool;

/// <summary>Proves each declared link with plain GETs: one per hop, no redirect followed by the client, no form posted, nothing retried.</summary>
internal sealed class EndpointLinkCheck(EndpointLinkSection section, SmokeClient client, SmokeReport report)
{
    /// <summary>Runs every link in label order.</summary>
    /// <param name="ct">Cancels the requests.</param>
    internal async Task Run(CancellationToken ct)
    {
        var walker = new EndpointLinkWalker(client, section);
        foreach (var link in section.Items)
        {
            await report.Add(await walker.Judge(link, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }
    }
}
