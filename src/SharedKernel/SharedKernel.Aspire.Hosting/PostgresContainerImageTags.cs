namespace SharedKernel.Aspire.Hosting;

/// <summary>
/// A pinned PostgreSQL server image, for <c>AddPostgres(...).WithImageTag(Tag).WithImageSHA256(Digest)</c>. Only constants: referencing them
/// does not bring <c>Aspire.Hosting.PostgreSQL</c> into an AppHost that does not use PostgreSQL.
/// </summary>
public static class PostgresContainerImageTags
{
    /// <summary>The registry, <c>docker.io</c>, the same as the Aspire PostgreSQL integration's default.</summary>
    public const string Registry = "docker.io";

    /// <summary>The image, <c>library/postgres</c>, the same as the Aspire PostgreSQL integration's default.</summary>
    public const string Image = "library/postgres";

    /// <summary>The tag, <c>18.7</c>.</summary>
    public const string Tag = "18.7";

    /// <summary>The SHA-256 digest of <c>docker.io/library/postgres:18.7</c>, without the <c>sha256:</c> prefix.</summary>
    public const string Digest = "6ffe8a1f493d046f17c6ba72238347d9b9c63bf90d1dd385ecee394942eaf8bc";
}
