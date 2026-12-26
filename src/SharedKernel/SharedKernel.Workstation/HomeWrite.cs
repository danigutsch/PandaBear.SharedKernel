using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>The content and the permissions that a file of the home directory should have.</summary>
/// <param name="Descent">The way to the file.</param>
/// <param name="Observed">The file as it was read, or <see langword="null"/> when it did not exist.</param>
/// <param name="Content">The content it should have.</param>
/// <param name="Access">Which permissions it should have.</param>
/// <param name="IsExecutable">Whether its owner can run it.</param>
internal sealed record HomeWrite(HomeDescent Descent, InstalledFile? Observed, ReadOnlyMemory<byte> Content, HomeFileAccess Access, bool IsExecutable = false)
{
    /// <summary>Reads the file below the home directory without changing anything.</summary>
    /// <returns>The file, or <see langword="null"/> when it does not exist.</returns>
    /// <exception cref="IOException">The file or a directory on the way cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The file or a directory on the way must not be used.</exception>
    public static async Task<InstalledFile?> Observe(HomeDescent descent, CancellationToken cancellationToken)
    {
        using var location = HomeLocation.Find(descent);
        return location is null ? null : await InstalledFile.Read(location.Path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the change that the file needs, or <see langword="null"/>.</summary>
    public PlannedChange? Plan()
    {
        if (IsRight(Observed) && Observed?.Leftover is null)
        {
            return null;
        }

        var verb = Observed switch
        {
            null => "create",
            _ when IsRight(Observed) => "remove a leftover name of",
            _ when Observed.Content.Span.SequenceEqual(Content.Span) => "correct the permissions of",
            _ => "update",
        };
        return StepGuard.Change($"{verb} {Descent.Target}", ChangePrivilege.Unprivileged, Apply);
    }

    /// <summary>
    /// Replaces the file under the lock of the home directory, only when it is still the one that was observed. The new file appears complete
    /// and with its permissions, so a replaced one never leaves wider permissions behind.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file changed after it was observed. It is kept.</exception>
    private async Task Apply(CancellationToken cancellationToken)
    {
        using var location = HomeLocation.Create(Descent);
        var current = await InstalledFile.ReadAndTidy(location.Path, cancellationToken).ConfigureAwait(false);
        if (IsRight(current))
        {
            return;
        }

        if (!InstalledFile.AreSame(current, Observed) || !Publish(location.Path, cancellationToken))
        {
            throw new InvalidOperationException($"{Descent.Target} changed after it was read, and was kept. Run the command again.");
        }
    }

    private bool IsRight(InstalledFile? file) =>
        file is not null
        && file.Content.Span.SequenceEqual(Content.Span)
        && (file.Mode is not { } mode || HomeFileModes.IsRight(Access, IsExecutable, mode));

    private bool Publish(string path, CancellationToken cancellationToken)
    {
        if (Observed is null && Access == HomeFileAccess.OwnerOnly)
        {
            return SecureFile.TryCreate(path, Content.Span, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            AtomicFile.Replace(path, Content.Span);
        }
        else
        {
            AtomicFile.Replace(path, Content.Span, HomeFileModes.Desired(Access, IsExecutable, Observed?.Mode));
        }

        return true;
    }
}
