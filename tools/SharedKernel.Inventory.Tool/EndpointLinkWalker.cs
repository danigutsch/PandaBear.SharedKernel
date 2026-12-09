namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Walks the redirect chain of a link, one inspected GET per hop and none followed by the client, and requires every host in it to be a name inside the lab
/// domain. A 4xx or 5xx answer carries no <c>Location</c> to leave on, so it ends the walk: health is not this check's job unless a status is declared.
/// </summary>
internal sealed class EndpointLinkWalker(SmokeClient client, EndpointLinkSection section)
{
    /// <summary>Judges one link.</summary>
    /// <param name="link">The link.</param>
    /// <param name="ct">Cancels the requests.</param>
    internal async Task<SmokeVerdict> Judge(EndpointLink link, CancellationToken ct)
    {
        if (EndpointLinkHost.Outside(link.Url, section.Domain) is { } declared)
        {
            return SmokeVerdict.Fail($"{link.Label} {link.Url}: points at {declared}");
        }

        var current = link.Url;
        for (var hop = 0; hop < section.MaxHops; hop++)
        {
            var answer = await client.Get(current, null, ct).ConfigureAwait(false);
            if (answer.Status == 0)
            {
                return SmokeVerdict.Fail($"{link.Label} {current}: unreachable: {SmokeText.Status(0)}");
            }

            if (hop == 0 && Declared(link, answer) is { } mismatch)
            {
                return SmokeVerdict.Fail($"{link.Label} {link.Url}: {mismatch}");
            }

            if (!answer.IsRedirect)
            {
                return SmokeVerdict.Pass($"{link.Url}: no hop off {section.Domain}" + (link.Address is null ? string.Empty : $" (connected to {link.Address})"));
            }

            if (answer.Location is not { Scheme: "http" or "https" } next)
            {
                return SmokeVerdict.Fail($"{link.Label} {link.Url}: {SmokeText.Status(answer.Status)} without an http or https Location after {hop + 1} request(s)");
            }

            if (EndpointLinkHost.Outside(next, section.Domain) is { } problem)
            {
                return SmokeVerdict.Fail($"{link.Label} {link.Url}: redirects to {problem} ({next})");
            }

            current = next;
        }

        return SmokeVerdict.Fail($"{link.Label} {link.Url}: more than {section.MaxHops} redirects, last hop {current}");
    }

    private static string? Declared(EndpointLink link, SmokeAnswer first)
    {
        if (link.Status is { } status && first.Status != status)
        {
            return $"answered {SmokeText.Status(first.Status)}, declared {status}";
        }

        if (link.RedirectTo is { } target && (first.Location is null || EndpointLinkReader.Normalise(first.Location) != EndpointLinkReader.Normalise(target)))
        {
            return $"redirects to '{SmokeText.Excerpt(first.Location?.AbsoluteUri ?? "nothing")}', declared '{target}'";
        }

        return link.Marker is { } marker && !first.Body.Contains(marker, StringComparison.Ordinal)
            ? $"the body does not contain the declared marker '{SmokeText.Excerpt(marker)}'; an ingress error page is not the service"
            : null;
    }
}
