namespace SharedKernel.Inventory.Tool;

/// <summary>The outcome of reading a restored auth database: either what it holds or why it is not a database.</summary>
/// <param name="Snapshot">The content, or <see langword="null"/> when the database could not be read.</param>
/// <param name="Failure">The reason that it could not be read, or <see langword="null"/> when it could.</param>
internal sealed record NtfyAuthRead(NtfyAuthSnapshot? Snapshot, string? Failure)
{
    /// <summary>Creates the outcome of a database that was read.</summary>
    internal static NtfyAuthRead Of(NtfyAuthSnapshot snapshot) => new(snapshot, null);

    /// <summary>Creates the outcome of a database that is not usable.</summary>
    internal static NtfyAuthRead Refused(string failure) => new(null, failure);
}
