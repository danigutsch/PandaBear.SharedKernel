namespace Aspire.Hosting;

/// <summary>Pinned container image coordinates for the SeaweedFS resource.</summary>
internal static class SeaweedFsContainerImageTags
{
    /// <remarks>docker.io</remarks>
    public const string Registry = "docker.io";

    /// <remarks>chrislusf/seaweedfs</remarks>
    public const string Image = "chrislusf/seaweedfs";

    /// <remarks>4.39</remarks>
    public const string Tag = "4.39";

    /// <summary>The digest of the pinned image.</summary>
    public const string Digest = "c7d6c721b30ae711db766bbbfd40192776e263d4e51e22f57baef7bef93c12c6";
}
