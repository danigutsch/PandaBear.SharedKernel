namespace SharedKernel.Packages;

/// <summary>The properties that every entry of <c>.config/sharedkernel-externals.json</c> has.</summary>
internal abstract record ExternalAssetDocument
{
    /// <summary>The installed path, relative to the home directory.</summary>
    public required string Target { get; init; }

    /// <summary>The HTTPS address of the release asset.</summary>
    public required string Url { get; init; }

    /// <summary>The SHA-256 of the downloaded bytes.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Optional. The only platform that the entry is installed on.</summary>
    public string? Platform { get; init; }
}
