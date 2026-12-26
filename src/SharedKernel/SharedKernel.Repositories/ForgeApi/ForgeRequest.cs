using System.Net;

namespace SharedKernel.Repositories;

/// <summary>One request to the REST API of a forge.</summary>
/// <param name="Method">The method.</param>
/// <param name="Address">The absolute address.</param>
/// <param name="Expected">The status of success.</param>
internal sealed record ForgeRequest(HttpMethod Method, Uri Address, HttpStatusCode Expected)
{
    /// <summary>Gets the JSON body, or <see langword="null"/>.</summary>
    public byte[]? Body { get; init; }

    /// <summary>Gets another status that the caller handles, or <see langword="null"/>.</summary>
    public HttpStatusCode? Handled { get; init; }

    /// <summary>Gets the statuses with which the forge refuses to show an item, which the caller handles as a missing one.</summary>
    public IReadOnlyList<HttpStatusCode> Hidden { get; init; } = [];

    /// <summary>Gets the entity tag of the answer that the caller still has, or <see langword="null"/>.</summary>
    public string? EntityTag { get; init; }

    /// <summary>Gets the end of the message when the forge refuses the request.</summary>
    public string FailureDetail { get; init; } = ".";
}
