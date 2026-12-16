using System.Net;

namespace SharedKernel.Blazor.Tests;

/// <summary>Is an in-memory API that stores one name at a time and can lose the reply of a create, as a flaky network does.</summary>
internal sealed class CreatedNameRecord : ICreatedRecord<NameRequest>
{
    private static readonly Uri Location = new("/records/1", UriKind.Relative);

    /// <summary>Gets or sets the name that the API holds, or <see langword="null"/> before the first create.</summary>
    public string? Stored { get; private set; }

    /// <summary>Gets or sets whether the next create stores the record and then throws, as a lost reply does.</summary>
    public bool LoseNextReply { get; set; }

    /// <inheritdoc />
    public Task<HttpOutcome> Create(NameRequest request, CancellationToken ct)
    {
        if (Stored is not null)
        {
            return Task.FromResult(HttpOutcomeMapper.Status(HttpOutcomeKind.Conflict, HttpStatusCode.Conflict) with { Location = Location });
        }

        Stored = request.Name;
        return LoseNextReply
            ? throw new HttpRequestException("The reply was lost.")
            : Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.Created, Location));
    }

    /// <inheritdoc />
    public Task<HttpOutcome<NameRequest>> ReadStored(NameRequest request, CancellationToken ct) =>
        Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, new NameRequest(Stored!)));

    /// <inheritdoc />
    public bool AreSame(NameRequest first, NameRequest second) => first.Name == second.Name;
}
