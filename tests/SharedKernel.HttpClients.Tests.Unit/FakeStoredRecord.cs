using System.Net;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Is an in-memory API record that a test form saves, with the entity tag as its version.</summary>
internal sealed class FakeStoredRecord : IUpdatableRecord<StoredRecordForm>, ICreatedRecord<StoredRecordForm>
{
    /// <summary>The values that the API holds.</summary>
    public StoredRecordForm? Stored { get; set; }

    /// <summary>The version that the entity tag shows.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Whether the API already holds the record.</summary>
    public bool Exists { get; set; }

    /// <summary>The kind that a read answers with, or null for a success.</summary>
    public HttpOutcomeKind? ReadFails { get; set; }

    /// <summary>The calls that the API received, in order.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The entity tag of the current version.</summary>
    public string Tag => $"\"{Version}\"";

    /// <inheritdoc />
    public Task<HttpOutcome> Create(StoredRecordForm request, CancellationToken ct)
    {
        Calls.Add($"create:{request.Name}");
        if (Exists)
        {
            return Task.FromResult(HttpOutcomeMapper.Status(HttpOutcomeKind.Conflict, HttpStatusCode.Conflict) with { Location = new Uri("/records/1", UriKind.Relative) });
        }

        Exists = true;
        Stored = request;
        return Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.Created, new Uri("/records/1", UriKind.Relative)));
    }

    /// <inheritdoc />
    public Task<HttpOutcome<StoredRecordForm>> ReadStored(StoredRecordForm request, CancellationToken ct)
    {
        Calls.Add("read");
        if (ReadFails is { } kind)
        {
            return Task.FromResult(HttpOutcomeMapper.Status<StoredRecordForm>(kind, HttpStatusCode.InternalServerError));
        }

        return Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, Stored!) with { ETag = Tag });
    }

    /// <inheritdoc />
    public bool AreSame(StoredRecordForm first, StoredRecordForm second) => string.Equals(first.Name.Trim(), second.Name.Trim(), StringComparison.Ordinal);

    /// <inheritdoc />
    public Task<HttpOutcome> Update(StoredRecordForm request, string entityTag, CancellationToken ct)
    {
        Calls.Add($"update:{request.Name}:{entityTag}");
        if (entityTag != Tag)
        {
            return Task.FromResult(HttpOutcomeMapper.Status(HttpOutcomeKind.PreconditionFailed, HttpStatusCode.PreconditionFailed));
        }

        Stored = request;
        Version++;
        return Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, location: null));
    }
}
