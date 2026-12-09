namespace SharedKernel.Inventory.Tool;

/// <summary>What the server's checksum check says about every file of an import source.</summary>
internal sealed class ImmichImportPlan
{
    private ImmichImportPlan(IReadOnlyList<ImmichSourceFile> upload, int present, IReadOnlyList<string> trashed)
    {
        Upload = upload;
        Present = present;
        Trashed = trashed;
    }

    /// <summary>Gets the files to upload, one per distinct checksum, in path order.</summary>
    internal IReadOnlyList<ImmichSourceFile> Upload { get; }

    /// <summary>Gets how many files the server already holds, not in its trash.</summary>
    internal int Present { get; }

    /// <summary>Gets the files that the server holds only in its trash, which an upload cannot bring back.</summary>
    internal IReadOnlyList<string> Trashed { get; }

    /// <summary>Sorts the files by the server's verdict on their checksum.</summary>
    internal static ImmichImportPlan Create(IReadOnlyList<ImmichSourceFile> files, IReadOnlyDictionary<string, ImmichUploadVerdict> verdicts)
    {
        var absent = files.Where(file => verdicts[file.Relative] == ImmichUploadVerdict.Absent).DistinctBy(static file => file.Checksum, StringComparer.Ordinal).ToArray();
        return new(absent, files.Count(file => verdicts[file.Relative] == ImmichUploadVerdict.Present),
            [.. files.Where(file => verdicts[file.Relative] == ImmichUploadVerdict.Trashed).Select(static file => file.Relative)]);
    }
}
