using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// Writes a private file on a system whose permissions are access control lists. Every directory on the way and the open file are checked,
/// so neither a link nor inherited access can expose the content. The content is staged in a file that is private from its start.
/// </summary>
/// <param name="access">Creates and checks private files.</param>
/// <param name="descent">The way to the file.</param>
internal sealed class PrivateWrite(EngineFileAccess access, HomeDescent descent)
{
    /// <summary>Reads the file.</summary>
    /// <returns>The file, or <see langword="null"/> when it does not exist.</returns>
    /// <exception cref="InvalidOperationException">Another account could change a directory on the way, or the entry is no regular file.</exception>
    public async Task<InstalledFile?> Observe(CancellationToken cancellationToken) =>
        CheckDirectories(isCreating: false) ? await InstalledFile.Read(PathOf(descent.Name), cancellationToken).ConfigureAwait(false) : null;

    /// <summary>Returns the change that the file needs, or <see langword="null"/>.</summary>
    /// <param name="observed">The file as it was read, or <see langword="null"/>.</param>
    /// <param name="content">The content it should have.</param>
    public PlannedChange? Plan(InstalledFile? observed, ReadOnlyMemory<byte> content)
    {
        var isSame = observed is not null && observed.Content.Span.SequenceEqual(content.Span);
        if (isSame && IsPrivate(PathOf(descent.Name)))
        {
            return null;
        }

        var verb = observed is null ? "create" : isSame ? "correct the permissions of" : "update";
        return StepGuard.Change($"{verb} {descent.Target}", ChangePrivilege.Unprivileged, async stop => await Apply(observed, content, stop).ConfigureAwait(false));
    }

    /// <summary>Replaces the file, only when it is still the one that was observed.</summary>
    /// <exception cref="InvalidOperationException">The file changed after it was observed, or a directory or the new file is not private.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public async Task Apply(InstalledFile? observed, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        _ = CheckDirectories(isCreating: true);
        var path = PathOf(descent.Name);
        var staged = PathOf($".{descent.Name}.{Guid.NewGuid():N}.tmp");
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Stage(staged, content.Span);
            var current = await InstalledFile.Read(path, cancellationToken).ConfigureAwait(false);
            if (!InstalledFile.AreSame(current, observed))
            {
                throw new InvalidOperationException($"{descent.Target} changed after it was read, and was kept. Run the command again.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(staged, path, overwrite: observed is not null);
        }
        finally
        {
            File.Delete(staged);
        }

        if (!IsPrivate(path))
        {
            throw new InvalidOperationException($"{descent.Target} was written, but other accounts have access to it. Check its permissions.");
        }
    }

    private void Stage(string path, ReadOnlySpan<byte> content)
    {
        using var stream = access.OpenPrivate(path, FileMode.CreateNew);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    private string PathOf(string name) => Path.Join([descent.Home, .. descent.Directories, name]);

    /// <summary>Checks every directory on the way, and creates the missing ones when asked.</summary>
    /// <returns>Whether all of them exist.</returns>
    private bool CheckDirectories(bool isCreating)
    {
        var current = descent.Home;
        var isEnclosed = access.CheckAncestor(current, isEnclosed: false);
        foreach (var name in descent.Directories)
        {
            current = Path.Join(current, name);
            if (Path.Exists(current) || new DirectoryInfo(current).LinkTarget is not null)
            {
                isEnclosed = access.CheckAncestor(current, isEnclosed);
            }
            else if (isCreating)
            {
                access.CreateDirectory(current);
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Opens the file and checks the open one.</summary>
    private bool IsPrivate(string path)
    {
        try
        {
            access.OpenPrivate(path, FileMode.Open).Dispose();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
