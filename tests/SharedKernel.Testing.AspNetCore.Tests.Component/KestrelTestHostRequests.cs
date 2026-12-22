namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>Sends requests to a started test host the way a real client does.</summary>
internal static class KestrelTestHostRequests
{
    /// <summary>Gets the body of a page of the host over its loopback socket.</summary>
    /// <typeparam name="TEntryPoint">The entry point of the application the host serves.</typeparam>
    /// <param name="host">The started host.</param>
    /// <param name="path">The root-relative address of the page.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<string> Get<TEntryPoint>(this KestrelTestHost<TEntryPoint> host, string path, CancellationToken ct)
        where TEntryPoint : class
    {
        ArgumentNullException.ThrowIfNull(host);
        using var client = new HttpClient { BaseAddress = host.BaseAddress };
        return await client.GetStringAsync(new Uri(path, UriKind.Relative), ct);
    }
}
