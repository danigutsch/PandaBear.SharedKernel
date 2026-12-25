namespace SharedKernel.Packages;

/// <summary>A compression that an external program decodes, because .NET has no decoder for it.</summary>
/// <param name="Program">The program that decodes a file to its standard output with <c>-dc</c>.</param>
/// <param name="Extension">The file extension of a file in this compression.</param>
internal sealed record ExternalCompression(string Program, string Extension)
{
    /// <summary>Gets the xz compression.</summary>
    public static ExternalCompression Xz { get; } = new("xz", ".xz");

    /// <summary>Gets the bzip2 compression.</summary>
    public static ExternalCompression Bzip2 { get; } = new("bzip2", ".bz2");

    /// <summary>Gets the problem to report when the program is not found.</summary>
    public string MissingMessage => $"{Program} was not found on PATH; it is required to decompress this asset.";
}
