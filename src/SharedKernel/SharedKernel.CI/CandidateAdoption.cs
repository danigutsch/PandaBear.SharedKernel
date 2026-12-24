using System.Text;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>Moves a consumer repository to a published candidate, as <see cref="CandidateAdopter.Adopt"/> describes.</summary>
internal static class CandidateAdoption
{
    private const string PropsName = "Directory.Packages.props";
    private const string ToolsName = ".config/dotnet-tools.json";

    /// <summary>The largest file that is searched for the previous version; a larger one is not a text file that pins a version.</summary>
    private const long MaxSearchedBytes = 16 * 1024 * 1024;

    /// <summary>Plans the move, and with <see cref="CandidateAdoptionRequest.Force"/> performs it.</summary>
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
        var files = listed.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var solution = request.Solution is null ? null : Relative(request.Root, request.Solution);
        var restores = LockFileRestores.Plan(request.Root, solution, files);

        var pinName = Relative(request.Root, request.Pin);
        var previous = File.Exists(request.Pin)
            ? CandidatePin.Parse(await BoundedFile.Read(request.Pin, CandidatePin.MaxBytes, "The pin " + request.Pin, ct).ConfigureAwait(false), "The pin " + request.Pin)
            : null;
        var pinned = previous is not null && previous.IdentityDifferences(released).Length == 0;
        var moved = previous is null || previous.PackageVersion == version ? null : previous.PackageVersion;

        List<string> changes = [pinned ? $"{pinName}: already {version}" : $"{pinName}: {previous?.PackageVersion ?? "none"} to {version}"];
        List<string> notes = [];
        if (sdkNote is not null)
        {
            notes.Add(sdkNote);
        }

        var props = await PlanProps(request.Root, moved, version, changes, notes, ct).ConfigureAwait(false);
        var tools = await PlanTools(request.Root, version, changes, ct).ConfigureAwait(false);
        changes.Add("Lock files: " + string.Join(", ", restores.Select(static restore => restore.Label)));

        if (request.Force)
        {
            var staging = new CandidateStagingRequest(request.Root, request.Pin, null, request.Output, null);
            await CandidateStaging.Run(staging, manifest, release, services, output, error, ct).ConfigureAwait(false);
            await Write(request.Root, PropsName, props, ct).ConfigureAwait(false);
            await Write(request.Root, ToolsName, tools, ct).ConfigureAwait(false);
            foreach (var (arguments, _) in restores)
            {
                await machine.Run("dotnet", arguments, request.Root, ct).ConfigureAwait(false);
            }

            if (!pinned)
            {
                await WritePin(request.Pin, manifest).ConfigureAwait(false);
            }

            if (moved is not null)
            {
                notes.AddRange(await StillNaming(request.Root, files, moved, ct).ConfigureAwait(false));
            }
        }

        var header = request.Force
            ? $"Adopted {version} of library revision {released.LibraryRevision}:"
            : $"Adopting {version} of library revision {released.LibraryRevision} would change the following; --force writes it:";
        await output.WriteLineAsync(header.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        foreach (var change in changes)
        {
            await output.WriteLineAsync(("  " + change).AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }

        foreach (var note in notes)
        {
            await error.WriteLineAsync(ControlCharacters.Escape(note).AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static async Task<byte[]?> PlanProps(string root, string? moved, string version, List<string> changes, List<string> notes, CancellationToken ct)
    {
        var path = Path.Combine(root, PropsName);
        if (!File.Exists(path))
        {
            return null;
        }

        var content = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        var places = moved is null ? [] : PinnedVersionText.Occurrences(content, Encoding.UTF8.GetBytes(moved));
        if (places.Count > 0)
        {
            changes.Add($"{PropsName}: {places.Count} version{(places.Count == 1 ? string.Empty : "s")}");
            return PinnedVersionText.Splice(content, places, Encoding.UTF8.GetByteCount(moved!), Encoding.UTF8.GetBytes(version));
        }

        if (PinnedVersionText.Occurrences(content, Encoding.UTF8.GetBytes(version)).Count > 0)
        {
            changes.Add($"{PropsName}: already {version}");
        }
        else
        {
            notes.Add(moved is null
                ? $"{PropsName} does not name {version}; set the version by hand."
                : $"{PropsName} names neither {moved} nor {version}; set the version by hand.");
        }

        return null;
    }

    private static async Task<byte[]?> PlanTools(string root, string version, List<string> changes, CancellationToken ct)
    {
        var path = Path.Combine(root, ToolsName);
        if (!File.Exists(path))
        {
            return null;
        }

        var content = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        var (places, tools) = PinnedVersionText.ToolVersions(content, version);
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

    private static async Task Write(string root, string name, byte[]? content, CancellationToken ct)
    {
        if (content is not null)
        {
            await File.WriteAllBytesAsync(Path.Combine(root, name), content, ct).ConfigureAwait(false);
        }
    }

    private static async Task WritePin(string pin, byte[] manifest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(pin)!);
        var staged = pin + ".adopting";
        await File.WriteAllBytesAsync(staged, manifest, CancellationToken.None).ConfigureAwait(false);
        File.Move(staged, pin, overwrite: true);
    }

    /// <summary>
    /// Reads every listed file of at most <see cref="MaxSearchedBytes"/> whole and reports those that name
    /// <paramref name="moved"/>. That is one read per file of the repository; search with Git instead if a repository
    /// ever makes that slow.
    /// </summary>
    private static async Task<List<string>> StillNaming(string root, string[] files, string moved, CancellationToken ct)
    {
        var version = Encoding.UTF8.GetBytes(moved);
        List<string> notes = [];
        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            var info = new FileInfo(Path.Combine(root, file));
            if (info.Exists && info.Length <= MaxSearchedBytes && PinnedVersionText.Occurrences(await File.ReadAllBytesAsync(info.FullName, ct).ConfigureAwait(false), version).Count > 0)
            {
                notes.Add($"{file} still names {moved}.");
            }
        }

        return notes;
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
