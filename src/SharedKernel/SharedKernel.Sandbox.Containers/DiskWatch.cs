using System.Globalization;
using System.IO.Enumeration;

namespace SharedKernel.Sandbox.Containers;

/// <summary>Watches how many bytes the files of a command hold and how much space stays free on the disks that it writes to.</summary>
/// <param name="directories">The directories whose files count.</param>
/// <param name="disks">A path on each disk that must keep free space.</param>
/// <param name="limits">The limits.</param>
/// <param name="freeBytes">Returns the bytes free on the disk of a path.</param>
internal sealed class DiskWatch(IReadOnlyList<string> directories, IReadOnlyList<string> disks, SandboxLimits limits, Func<string, long> freeBytes)
{
    /// <summary>How often the watch looks.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    // WHY: hidden files count too, and a directory the command made unreadable cannot be counted, which the free space still bounds.
    private static readonly EnumerationOptions Everything = new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true };

    private volatile bool _isReached;

    /// <summary>Gets a value indicating whether the watch stopped the command.</summary>
    public bool IsReached => _isReached;

    /// <summary>Returns a watch over the workspace and home directory of a command, and the disk of the containers.</summary>
    /// <param name="command">The command.</param>
    /// <param name="storage">The directory where Podman keeps containers, which holds the changes to an isolated home directory.</param>
    /// <returns>The watch.</returns>
    public static DiskWatch For(SandboxCommand command, string storage) =>
        new([command.Workspace, command.Home], [command.Workspace, command.Home, storage], command.Limits, static path => new DriveInfo(path).AvailableFreeSpace);

    /// <summary>Returns the bytes that the files of the directories hold. Links do not count.</summary>
    /// <returns>The bytes.</returns>
    public long UsedBytes() => directories.Sum(static directory => new FileSystemEnumerable<long>(directory, static (ref entry) => entry.Length, Everything)
    {
        ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory && (entry.Attributes & FileAttributes.ReparsePoint) == 0,
        ShouldRecursePredicate = static (ref entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0,
    }.Sum());

    /// <summary>Returns whether the files hold more bytes than the limit, or a disk has less space free than it must keep.</summary>
    /// <returns><see langword="true"/> when a limit is reached.</returns>
    public bool IsExceeded() => disks.Any(disk => freeBytes(disk) < limits.FreeDisk) || UsedBytes() > limits.Disk;

    /// <summary>Checks that every disk has the space free that it must keep.</summary>
    /// <exception cref="InvalidOperationException">A disk has less.</exception>
    public void CheckStart()
    {
        foreach (var disk in disks)
        {
            var free = freeBytes(disk);
            if (free < limits.FreeDisk)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The disk of {disk} has {free} bytes free, and a command needs {limits.FreeDisk}."));
            }
        }
    }

    /// <summary>Looks at every interval until a limit is reached, and then stops the command. A failure stops it too.</summary>
    /// <param name="interval">The time between two looks.</param>
    /// <param name="stop">Stops the command, and ends the watch when the command ends first.</param>
    /// <returns>A task that ends with the watch.</returns>
    public async Task Watch(TimeSpan interval, CancellationTokenSource stop)
    {
        try
        {
            while (!IsExceeded())
            {
                await Task.Delay(interval, TimeProvider.System, stop.Token).ConfigureAwait(false);
            }

            _isReached = true;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // WHY: the command ended, so there is nothing left to watch.
        }
        finally
        {
            // WHY: a watch that fails stops the command too, so that no command runs unwatched.
            await stop.CancelAsync().ConfigureAwait(false);
        }
    }
}
