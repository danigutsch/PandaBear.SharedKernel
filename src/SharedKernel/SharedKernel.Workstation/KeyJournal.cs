using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Replaces a file such as <c>authorized_keys</c> through an atomic exchange with a staged file whose name records the operation. The file is
/// complete at every moment, an interrupted exchange can be finished later, and a file that another program changed at the last moment comes
/// back. Every displaced file stays in the recovery directory, so a save through a handle that was already open is not lost.
/// </summary>
/// <param name="ssh">The held directory of the file.</param>
/// <param name="recovery">The held recovery directory.</param>
/// <param name="recoveryName">The name of the recovery directory.</param>
/// <param name="device">The device, or another word that marks the records of one user of the journal.</param>
/// <param name="target">The file below the home directory.</param>
[SupportedOSPlatform("linux")]
internal sealed class KeyJournal(LinuxHeldDirectory ssh, LinuxHeldDirectory recovery, string recoveryName, string device, string target) : IDisposable
{
    private const string AuthorizedKeys = $".ssh/{AuthorizedKeysText.FileName}";

    /// <summary>Gets a path of the recovery directory that stays right until disposal.</summary>
    public string RecoveryPath => recovery.AnchorPath;

    private string Active => ssh.PathOf(target[DirectoryOf(target).Length..]);

    private InvalidOperationException Unclear => new(
        $"{target} changed while it was published. Check it and the entries in {DirectoryOf(target)}{recoveryName} that start with {KeyExchangeRecord.Prefix}, and move those away.");

    /// <summary>Opens the recovery directory, which must be for its owner only.</summary>
    /// <param name="ssh">The held directory of the file.</param>
    /// <param name="recoveryName">The name of the recovery directory.</param>
    /// <param name="device">The device, or another word that marks the records of one user of the journal.</param>
    /// <param name="create">Whether to create a missing directory.</param>
    /// <param name="target">The file below the home directory.</param>
    /// <returns>The journal, or <see langword="null"/> when the directory is missing and is not created.</returns>
    /// <exception cref="InvalidOperationException">The directory has other permissions or another owner.</exception>
    public static KeyJournal? Open(LinuxHeldDirectory ssh, string recoveryName, string device, bool create, string target = AuthorizedKeys)
    {
        var recovery = create ? ssh.OpenOrCreateChild(recoveryName, HomeFileModes.OwnerOnlyDirectory) : ssh.OpenChild(recoveryName);
        if (recovery is null)
        {
            return null;
        }

        var status = recovery.ReadStatus();
        if (status.IsOwnedByCurrentUser && status.Mode == HomeFileModes.OwnerOnlyDirectory)
        {
            return new KeyJournal(ssh, recovery, recoveryName, device, target);
        }

        recovery.Dispose();
        throw new InvalidOperationException($"The directory {DirectoryOf(target)}{recoveryName} must belong to the account and have the permissions 0700.");
    }

    /// <summary>Checks an interrupted exchange without changing anything.</summary>
    /// <returns>Whether there is one that <see cref="Recover"/> can finish.</returns>
    /// <exception cref="InvalidOperationException">What is there needs a decision of the user.</exception>
    public async Task<bool> IsInterrupted(CancellationToken cancellationToken)
    {
        if (Pending() is not { } record)
        {
            return false;
        }

        var (displaced, current) = await Sides(record, InstalledFile.Read, cancellationToken).ConfigureAwait(false);
        return record.IsNew(displaced) || record.IsNew(current) ? true : throw Unclear;
    }

    /// <summary>Finishes or undoes an interrupted exchange.</summary>
    /// <exception cref="InvalidOperationException">What is there needs a decision of the user, or another program's change was restored.</exception>
    public async Task Recover(CancellationToken cancellationToken)
    {
        if (Pending() is { } record)
        {
            await Finish(record, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Replaces the published file, which must still be the expected one.</summary>
    /// <param name="expected">The published file as it was read.</param>
    /// <param name="content">The new content.</param>
    /// <param name="exchange">Exchanges two names, or returns <see langword="false"/> when the file system cannot.</param>
    /// <param name="cancellationToken">Cancels the work before the exchange. An exchange is always finished.</param>
    /// <exception cref="InvalidOperationException">Another program changed the file, whose version was restored, or the file system has no exchange.</exception>
    /// <exception cref="IOException">The staged file cannot be written, or the names cannot be exchanged.</exception>
    public async Task Replace(InstalledFile expected, ReadOnlyMemory<byte> content, Func<string, string, bool> exchange, CancellationToken cancellationToken)
    {
        ssh.Flush();
        var temporary = recovery.PathOf($"prepare.{Guid.NewGuid():N}");
        if (!SecureFile.TryCreate(temporary, content.Span, cancellationToken))
        {
            throw new IOException("The staged file could not be created.");
        }

        KeyExchangeRecord record = new(
            device,
            expected.Inode,
            expected.Mode!.Value,
            AuthorizedKeysText.Digest(expected.Content.Span),
            UnixFileStatus.ReadPath(temporary).Inode,
            AuthorizedKeysText.Digest(content.Span));
        var pending = recovery.PathOf(record.FileName);
        File.Move(temporary, pending);
        recovery.Flush();
        cancellationToken.ThrowIfCancellationRequested();
        RequireInPlace();
        if (!exchange(pending, Active))
        {
            Archive(record, "proposal");
            throw new InvalidOperationException($"The file system cannot exchange two names atomically, so {target} was not changed.");
        }

        Flush();

        // WHY: A canceled run that stopped here would leave a change of another program out of place until the next run.
        await Finish(record, CancellationToken.None).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => recovery.Dispose();

    /// <summary>Returns the directory of a file with its last separator, or an empty text for a file of the home directory itself.</summary>
    private static string DirectoryOf(string target) => target[..(target.LastIndexOf('/', StringComparison.Ordinal) + 1)];

    private async Task Finish(KeyExchangeRecord record, CancellationToken cancellationToken)
    {
        RequireInPlace();
        var (displaced, current) = await Sides(record, InstalledFile.ReadAndTidy, cancellationToken).ConfigureAwait(false);
        if (record.IsNew(displaced))
        {
            // WHY: The interruption came before the exchange, or right after one that was undone. The published file is the right one either way.
            Archive(record, "proposal");
            return;
        }

        if (record.IsOld(displaced))
        {
            Archive(record, "previous");
            if (!record.IsNew(current))
            {
                throw Unclear;
            }

            return;
        }

        if (!record.IsNew(current))
        {
            throw Unclear;
        }

        // WHY: Another program changed the file between the last read and the exchange. If it changes the other side now too, that version stays
        // in the recovery directory.
        if (!AtomicExchange.TryExchange(recovery.PathOf(record.FileName), Active))
        {
            throw Unclear;
        }

        Flush();
        Archive(record, "rollback");
        throw new InvalidOperationException(
            $"Another program changed {target} at the same time, and its version was kept. Check it, and run the command again.");
    }

    private KeyExchangeRecord? Pending()
    {
        var names = Directory.EnumerateFileSystemEntries(recovery.AnchorPath, KeyExchangeRecord.Prefix + "*").Take(2).Select(Path.GetFileName).ToArray();
        return names switch
        {
            [] => null,
            [{ } name] => KeyExchangeRecord.Parse(name, device) ?? throw Unclear,
            _ => throw Unclear,
        };
    }

    private async Task<(InstalledFile Displaced, InstalledFile Current)> Sides(
        KeyExchangeRecord record, Func<string, CancellationToken, Task<InstalledFile?>> read, CancellationToken cancellationToken)
    {
        try
        {
            var displaced = await read(recovery.PathOf(record.FileName), cancellationToken).ConfigureAwait(false);
            var current = await read(Active, cancellationToken).ConfigureAwait(false);
            return displaced is not null && current is not null ? (displaced, current) : throw new IOException("A side of the exchange is missing.");
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                $"{exception.Message} It is {DirectoryOf(target)}{recoveryName}/{record.FileName} of an interrupted change, or {target}.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw Unclear;
        }
    }

    private void Archive(KeyExchangeRecord record, string kind)
    {
        // WHY: The names sort by time, so the oldest file can be found.
        File.Move(recovery.PathOf(record.FileName), recovery.PathOf($"{kind}.{Guid.CreateVersion7():N}"));
        Flush();
    }

    private void Flush()
    {
        ssh.Flush();
        recovery.Flush();
    }

    private void RequireInPlace()
    {
        if (!recovery.IsAt(ssh.PathOf(recoveryName)))
        {
            throw Unclear;
        }
    }
}
