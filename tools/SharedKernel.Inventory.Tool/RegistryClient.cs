namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads which digest a tag serves from an OCI distribution registry, anonymously, which is the unauthenticated pull path that a host or a CI runner uses. It asks
/// for the index media types first, because without them a registry may answer with a per-architecture manifest whose digest is not what a pull of the tag resolves.
/// The token flow is discovered from the <c>WWW-Authenticate</c> challenge of <c>/v2/</c>. Every request is a read, has its own deadline, follows no redirect, and
/// every body is bounded. A token is never printed. Plain HTTP is used for a loopback registry only.
/// </summary>
internal sealed class RegistryClient(HttpClient http, TimeSpan deadline)
{

    private static readonly string ManifestTypes = string.Join(',',
        "application/vnd.oci.image.index.v1+json",
        "application/vnd.docker.distribution.manifest.list.v2+json",
        "application/vnd.oci.image.manifest.v1+json",
        "application/vnd.docker.distribution.manifest.v2+json");

    private readonly RegistryTransport transport = new(http, deadline);
    private readonly RegistryToken authorization = new(new RegistryTransport(http, deadline));
    private readonly Dictionary<string, RegistryAnswer> answers = new(StringComparer.Ordinal);

    /// <summary>Gets the media types that every manifest request accepts, index types first.</summary>
    public static string Accept => ManifestTypes;

    /// <summary>Asks the registry which digest <paramref name="repository"/>:<paramref name="tag"/> serves right now.</summary>
    /// <param name="repository">The repository as written in a reference, with or without a registry host.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">Cancels the read.</param>
    public async Task<RegistryAnswer> Digest(string repository, string tag, CancellationToken ct)
    {
        // WHY: The same reference written in several places is asked once, so every place is judged against one answer.
        var key = ImageName.Canonical(repository) + ":" + tag;
        if (answers.TryGetValue(key, out var known))
        {
            return known;
        }

        var answer = await Read(repository, tag, ct).ConfigureAwait(false);
        if (answer.Outcome != RegistryOutcome.Unreachable)
        {
            answers[key] = answer;
        }

        return answer;
    }

    private async Task<RegistryAnswer> Read(string repository, string tag, CancellationToken ct)
    {
        var (host, path) = ImageName.Split(repository);
        var apiHost = ImageName.ApiHost(host);
        if (!ImageName.IsValidPath(path) || !ImageName.IsValidTag(tag) || Origin(apiHost) is not { } origin)
        {
            return RegistryAnswer.Unusable("the name is not a valid image reference");
        }

        var token = await authorization.Read(origin, path, ct).ConfigureAwait(false);
        if (token.Answer is { } failure)
        {
            return failure;
        }

        var reply = await transport.Send(HttpMethod.Head, new Uri(origin, $"/v2/{path}/manifests/{tag}"), token.Value, ManifestTypes, 0, ct).ConfigureAwait(false);
        if (reply is null)
        {
            return RegistryAnswer.Unreachable();
        }

        // WORKAROUND: Docker-Content-Digest is the documented header; quay answers with the digest in ETag instead, quoted, and may weaken it to W/"sha256:...".
        var found = reply.Digest.Length > 0 ? reply.Digest : reply.ETag.StartsWith("W/", StringComparison.Ordinal) ? reply.ETag[2..].Trim('"') : reply.ETag.Trim('"');
        return reply.Status is < 200 or > 299 ? RegistryAnswer.Refused(reply.Status)
            // WHY: A success that carries neither header would otherwise compare equal to an empty pin and read as proof.
            : ImageName.IsDigest(found) ? RegistryAnswer.Served(found) : RegistryAnswer.Unusable("the registry answered without a usable digest");
    }

    private static Uri? Origin(string apiHost)
    {
        if (!Uri.TryCreate($"https://{apiHost}/", UriKind.Absolute, out var secure) || secure.UserInfo.Length > 0 || secure.AbsolutePath != "/" || secure.Query.Length > 0 || secure.Fragment.Length > 0)
        {
            return null;
        }

        return secure.IsLoopback ? new Uri($"http://{apiHost}/") : secure;
    }
}
