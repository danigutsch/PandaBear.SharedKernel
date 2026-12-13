using System.CommandLine;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// One import run against an open session: scan the source read-only, hash every file, ask the server which checksums it holds, upload only the rest and prove
/// the result from the server's own answers. Nothing here opens a file for writing or removes anything.
/// </summary>
internal static class ImmichImportRun
{
    private static readonly string[] MediaKinds = ["image", "video"];

    /// <summary>Rehearses or performs the import and returns the exit code.</summary>
    /// <exception cref="HttpRequestException">The server refused a request.</exception>
    /// <exception cref="InvalidDataException">An answer is not in the documented shape.</exception>
    /// <exception cref="IOException">A file or directory of the source cannot be read.</exception>
    internal static async Task<int> Run(InvocationConfiguration io, ImmichPhotosDeclaration photos, ImmichApi api, string source, bool execute, CancellationToken ct)
    {
        var types = await api.Send(HttpMethod.Get, "server/media-types", null, ct).ConfigureAwait(false) as JsonObject ?? throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.");
        var extensions = new HashSet<string>(MediaKinds.SelectMany(kind => (types[kind] as JsonArray ?? throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.")).Select(static item => item is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw new InvalidDataException("The Immich response was incomplete or not in the documented shape."))), StringComparer.OrdinalIgnoreCase);
        var scan = ImmichSourceTree.Scan(source, photos, extensions);
        if (scan.Oversized.Count > 0)
        {
            await io.Error.WriteLineAsync($"Refusing: {scan.Oversized.Count} file(s) exceed the declared size limit, for example {ForgejoOutputText.Clean(scan.Oversized[0])}. Nothing was uploaded.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var files = await Hash(scan.Files, ct).ConfigureAwait(false);
        var before = await Total(api, ct).ConfigureAwait(false);
        var plan = ImmichImportPlan.Create(files, await ImmichUploadCheck.Ask(api, Checksums(files), ct).ConfigureAwait(false));
        await io.Output.WriteLineAsync($"Scanned {scan.Files.Count} media file(s); {scan.NotMedia} not media and {scan.Links} link(s) left alone. {plan.Upload.Count} to upload, {plan.Present} already on the server, {plan.Trashed.Count} only in its trash.".AsMemory(), ct).ConfigureAwait(false);
        if (!execute)
        {
            await io.Output.WriteLineAsync($"Rehearsed: {before} asset(s) on the server, nothing uploaded. Re-run with --execute.".AsMemory(), ct).ConfigureAwait(false);
            return plan.Trashed.Count == 0 ? 0 : 1;
        }

        var created = 0;
        foreach (var file in plan.Upload)
        {
            created += await ImmichUploader.Upload(api, photos, file, ct).ConfigureAwait(false) ? 1 : 0;
        }

        return await Prove(io, api, files, before, created, ct).ConfigureAwait(false);
    }

    private static async Task<int> Prove(InvocationConfiguration io, ImmichApi api, IReadOnlyList<ImmichSourceFile> files, long before, int created, CancellationToken ct)
    {
        var after = await Total(api, ct).ConfigureAwait(false);
        var verdicts = await ImmichUploadCheck.Ask(api, Checksums(files), ct).ConfigureAwait(false);
        var missing = files.Where(file => verdicts[file.Relative] != ImmichUploadVerdict.Present).Select(static file => file.Relative).ToArray();
        await io.Output.WriteLineAsync($"Imported: {before} -> {after} assets (+{after - before}); {created} created.".AsMemory(), ct).ConfigureAwait(false);
        foreach (var name in missing)
        {
            await io.Error.WriteLineAsync($"Not proven on the server: {ForgejoOutputText.Clean(name)}".AsMemory(), ct).ConfigureAwait(false);
        }

        if (created > 0 && after - before <= 0)
        {
            await io.Error.WriteLineAsync("The server holds no more assets than before the upload: an uploader that adds nothing is an import into the wrong account.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        return missing.Length == 0 ? 0 : 1;
    }

    private static Dictionary<string, string> Checksums(IReadOnlyList<ImmichSourceFile> files) => files.ToDictionary(static file => file.Relative, static file => file.Checksum, StringComparer.Ordinal);

    private static async Task<IReadOnlyList<ImmichSourceFile>> Hash(IReadOnlyList<ImmichSourceFile> files, CancellationToken ct)
    {
        var hashed = new List<ImmichSourceFile>(files.Count);
        foreach (var file in files)
        {
            hashed.Add(file with { Checksum = await ImmichChecksum.OfFile(file.Path, ct).ConfigureAwait(false) });
        }

        return hashed;
    }

    private static async Task<long> Total(ImmichApi api, CancellationToken ct)
        => await api.Send(HttpMethod.Get, "assets/statistics", null, ct).ConfigureAwait(false) is JsonObject { } statistics && statistics["total"] is JsonValue total && total.TryGetValue<long>(out var count)
            ? count : throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.");
}
