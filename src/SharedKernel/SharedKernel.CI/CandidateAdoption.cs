using System.Text;
using SharedKernel.IO;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>Moves a consumer repository to a published candidate, as <see cref="CandidateAdopter.Adopt"/> describes.</summary>
internal static class CandidateAdoption
{
    private const string PropsName = "Directory.Packages.props";
    private const string ToolsName = ".config/dotnet-tools.json";

    /// <summary>The largest file that is read for a version; a larger one is not a text file that pins a version.</summary>
    private const int MaxSearchedBytes = 16 * 1024 * 1024;

    /// <summary>Plans the move, and with <see cref="CandidateAdoptionRequest.Force"/> performs it.</summary>
    /// <exception cref="InvalidOperationException">
    /// The central package versions name neither the pinned version nor the new one, so a forced move would pin packages
    /// that the lock files do not hold.
    /// </exception>
    public static async Task Run(
        CandidateAdoptionRequest request,
        IReleaseAssets release,
        CiMachine machine,
        CandidateStagingServices services,
        TextWriter output,
        TextWriter error,
        CancellationToken ct)
    {
        var (manifest, released, sdkNote) = await CandidateRelease.Read(request, release, services, ct).ConfigureAwait(false);
        var version = released.PackageVersion;
        var listed = await machine.RunGit(["ls-files", "-z", "--cached", "--others", "--exclude-standard"], request.Root, ct).ConfigureAwait(false);
        var files = listed.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
        var solution = request.Solution is null ? null : Relative(request.Root, request.Solution);
        var restores = LockFileRestores.Plan(request.Root, solution, files);

        var pinName = Relative(request.Root, request.Pin);
        var previous = File.Exists(request.Pin)
            ? CandidatePin.Parse(await BoundedFile.Read(request.Pin, CandidatePin.MaxBytes, "The pin " + request.Pin, ct).ConfigureAwait(false), "The pin " + request.Pin)
            : null;
        var others = await PackageOwners.ReadBeside(request.Root, pinName, files, ct).ConfigureAwait(false);
        others.EnsureNone(pinName, released);
        var pinned = previous is not null && previous.IdentityDifferences(released).Length == 0;
        var moved = previous is null || previous.PackageVersion == version ? null : previous.PackageVersion;

        List<string> changes = [pinned ? $"{pinName}: already {version}" : $"{pinName}: {previous?.PackageVersion ?? "none"} to {version}"];
        List<string> notes = [];
        if (sdkNote is not null)
        {
            notes.Add(sdkNote);
        }

        var props = await PlanProps(request.Root, moved, version, others, changes, notes, ct).ConfigureAwait(false);
        var tools = await PlanTools(request.Root, version, others, changes, ct).ConfigureAwait(false);
        changes.Add("Lock files: " + string.Join(", ", restores.Select(static restore => restore.Label)));

        if (request.Force)
        {
            if (moved is not null && props.Unmoved is { } unmoved)
            {
                throw new InvalidOperationException(unmoved + " Then run the command again.");
            }

            var staging = others.NameManifest(new CandidateStagingRequest(request.Root, request.Pin, null, request.Output, null));
            await CandidateStaging.Run(staging, manifest, release, services, output, error, ct).ConfigureAwait(false);
            await Replace(Path.Combine(request.Root, PropsName), props.Content).ConfigureAwait(false);
            await Replace(Path.Combine(request.Root, ToolsName), tools).ConfigureAwait(false);
            foreach (var (arguments, _) in restores)
            {
                await machine.Run("dotnet", arguments, request.Root, ct).ConfigureAwait(false);
            }

            if (!pinned)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(request.Pin)!);
                await Replace(request.Pin, manifest).ConfigureAwait(false);
            }

            if (moved is not null)
            {
                notes.AddRange(await StillNaming(request.Root, files, moved, others, ct).ConfigureAwait(false));
            }
        }

        var header = request.Force
            ? $"Adopted {version} of library revision {released.LibraryRevision}:"
            : $"Adopting {version} of library revision {released.LibraryRevision} would change the following; --force writes it:";
        await Report(header, changes, notes, output, error).ConfigureAwait(false);
    }

    private static async Task Report(string header, List<string> changes, List<string> notes, TextWriter output, TextWriter error)
    {
        await output.WriteLineAsync(header.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        foreach (var change in changes)
        {
            await output.WriteLineAsync(("  " + ControlCharacters.Escape(change)).AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }

        foreach (var note in notes)
        {
            await error.WriteLineAsync(ControlCharacters.Escape(note).AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Plans the central package versions: the new content, or why the file is left to the caller.</summary>
    private static async Task<(byte[]? Content, string? Unmoved)> PlanProps(string root, string? moved, string version, PackageOwners others, List<string> changes, List<string> notes, CancellationToken ct)
    {
        var path = Path.Combine(root, PropsName);
        if (!File.Exists(path))
        {
            return default;
        }

        var content = await BoundedFile.Read(path, MaxSearchedBytes, path, ct).ConfigureAwait(false);
        var places = moved is null ? [] : PinnedVersionText.PropertyVersions(content, moved, others);
        if (places.Count > 0)
        {
            changes.Add($"{PropsName}: {places.Count} version{(places.Count == 1 ? string.Empty : "s")}");
            return (PinnedVersionText.Splice(content, places, Encoding.UTF8.GetByteCount(moved!), Encoding.UTF8.GetBytes(version)), null);
        }

        if (PinnedVersionText.PropertyVersions(content, version, others).Count > 0)
        {
            changes.Add($"{PropsName}: already {version}");
            return default;
        }

        var unmoved = moved is null
            ? $"{PropsName} does not name {version}; set the version by hand."
            : $"{PropsName} names neither {moved} nor {version}; set the version by hand.";
        notes.Add(unmoved);
        return (null, unmoved);
    }

    private static async Task<byte[]?> PlanTools(string root, string version, PackageOwners others, List<string> changes, CancellationToken ct)
    {
        var path = Path.Combine(root, ToolsName);
        if (!File.Exists(path))
        {
            return null;
        }

        var content = await BoundedFile.Read(path, MaxSearchedBytes, path, ct).ConfigureAwait(false);
        var (places, tools) = PinnedVersionText.ToolVersions(content, version, others);
        if (places.Count == 0)
        {
            changes.Add($"{ToolsName}: already {version}");
            return null;
        }

        changes.Add($"{ToolsName}: {string.Join(", ", tools)}");
        foreach (var (start, length) in places.AsEnumerable().Reverse())
        {
            content = PinnedVersionText.Splice(content, [start], length, Encoding.UTF8.GetBytes('"' + version + '"'));
        }

        return content;
    }

    /// <summary>Replaces <paramref name="path"/> in one step, so a run that is stopped leaves the previous file or the new one, never part of one.</summary>
    private static async Task Replace(string path, byte[]? content)
    {
        if (content is null)
        {
            return;
        }

        var staged = path + ".adopting";
        try
        {
            await File.WriteAllBytesAsync(staged, content, CancellationToken.None).ConfigureAwait(false);
            File.Move(staged, path, overwrite: true);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    /// <summary>
    /// Reads every listed regular file of at most <see cref="MaxSearchedBytes"/> whole and reports those that name
    /// <paramref name="moved"/>. A link is not followed, and a file that cannot be read is reported, because the move is
    /// complete by then. That is one read per file of the repository; search with Git instead if a repository ever makes
    /// that slow.
    /// </summary>
    private static async Task<List<string>> StillNaming(string root, string[] files, string moved, PackageOwners others, CancellationToken ct)
    {
        if (others.Versions.Contains(moved))
        {
            return [$"Another pin has {moved} too, so the files that still name it were not searched for."];
        }

        var version = Encoding.UTF8.GetBytes(moved);
        List<string> notes = [];
        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            try
            {
                var info = new FileInfo(Path.Combine(root, file));
                if (!info.Exists || info.LinkTarget is not null || (info.Attributes & (FileAttributes.Device | FileAttributes.ReparsePoint)) != 0)
                {
                    continue;
                }

                var content = await BoundedReader.ReadFile(info.FullName, MaxSearchedBytes, ct).ConfigureAwait(false);
                if (content is not null && PinnedVersionText.Occurrences(content, version).Count > 0)
                {
                    notes.Add($"{file} still names {moved}.");
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                notes.Add($"{file} was not searched for {moved}: {exception.Message}");
            }
        }

        return notes;
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
