using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared sources: bounded, relative to the declaration, never through a symbolic link, and with a failure for anything that cannot be read, so that a narrower walk is never a quiet one.</summary>
internal static class ImageSourceFiles
{
    private const int MaxFiles = 500;

    /// <summary>Reads every source, prints a failure for each one that cannot be read, and returns the files that could be.</summary>
    /// <param name="site">The declaration.</param>
    /// <param name="pins">Its pins section.</param>
    /// <param name="report">Receives a failure for each unreadable source.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<IReadOnlyList<ImageFile>> Read(ImagesSite site, ImagePinsSection pins, SmokeReport report, CancellationToken ct)
    {
        var files = new List<ImageFile>();
        foreach (var source in pins.Sources)
        {
            List<string> paths;
            try
            {
                paths = Paths(site.Directory, source);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                await report.Add(SmokeVerdict.Unproven($"{source.Path}: the source cannot be listed. {Reason(ex)}")).ConfigureAwait(false);
                continue;
            }

            if (source.Kind == ImageSourceKind.ComposeTree && paths.Count == 0)
            {
                await report.Add(SmokeVerdict.Unproven($"{source.Path}: no {source.Name} found, so no reference was proven")).ConfigureAwait(false);
            }

            foreach (var path in paths)
            {
                if (await Load(site.Directory, source, path, report, ct).ConfigureAwait(false) is { } file)
                {
                    files.Add(file);
                }
            }
        }

        return files;
    }

    private static async Task<ImageFile?> Load(string directory, ImageSource source, string path, SmokeReport report, CancellationToken ct)
    {
        try
        {
            var text = await EndpointFiles.ReadText(directory, path, ct).ConfigureAwait(false);
            return new(path, text, ImageReferences.Read(source, path, text));
        }
        catch (Exception ex) when (ex is IOException or FormatException)
        {
            await report.Add(SmokeVerdict.Unproven($"{path}: the file cannot be read. {Reason(ex)}")).ConfigureAwait(false);
            return null;
        }
    }

    private static string Reason(Exception ex) => ex is InvalidOperationException ? "A symbolic link is not followed." : ex.Message;

    private static List<string> Paths(string directory, ImageSource source)
    {
        if (source.Kind != ImageSourceKind.ComposeTree)
        {
            return [source.Path];
        }

        var found = new List<string>();
        Walk(RepositoryPath.Parse(source.Path).ResolveUnder(directory), source.Path, source.Name!, 0, found);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static void Walk(string directory, string relative, string name, int depth, List<string> found)
    {
        if (depth > 16)
        {
            throw new IOException("The tree is nested deeper than 16 directories.");
        }

        foreach (var entry in ImageDirectories.Entries(directory, relative))
        {
            if (entry is DirectoryInfo)
            {
                Walk(entry.FullName, $"{relative}/{entry.Name}", name, depth + 1, found);
            }
            else if (entry.Name == name)
            {
                if (found.Count >= MaxFiles)
                {
                    throw new IOException($"The tree holds more than {MaxFiles} files to read.");
                }

                found.Add($"{relative}/{entry.Name}");
            }
        }
    }
}
