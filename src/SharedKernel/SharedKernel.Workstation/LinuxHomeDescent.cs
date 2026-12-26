using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Goes down from the home directory through directories that are held open, so no name on the way can be exchanged for a link.</summary>
[SupportedOSPlatform("linux")]
internal static class LinuxHomeDescent
{
    /// <summary>Opens the home directory, which no other account may change.</summary>
    /// <param name="descent">The way that starts there.</param>
    /// <param name="isLocked">Whether to take its lock, which every change below it needs.</param>
    /// <exception cref="IOException">A part of the path is a symbolic link, or another command has the lock.</exception>
    /// <exception cref="InvalidOperationException">Another account can change the directory.</exception>
    public static LinuxHeldDirectory OpenHome(HomeDescent descent, bool isLocked)
    {
        var home = LinuxHeldDirectory.Open(descent.Home);
        try
        {
            descent.Require(home.ReadStatus(), descent.Home);
            return !isLocked || home.TryLock()
                ? home
                : throw new IOException("Another command is changing this home directory. Run this one again when it has ended.");
        }
        catch
        {
            home.Dispose();
            throw;
        }
    }

    /// <summary>Finds the place of the entry, or returns <see langword="null"/> when a directory on the way does not exist.</summary>
    public static HomeLocation? Find(HomeDescent descent) => Descend(descent, isLocked: false, static (parent, name) => parent.OpenChild(name));

    /// <summary>Creates the missing directories under the lock of the home directory.</summary>
    public static HomeLocation Create(HomeDescent descent) =>
        Descend(descent, isLocked: true, static (parent, name) => parent.OpenOrCreateChild(name, HomeFileModes.OwnerOnlyDirectory))!;

    private static HomeLocation? Descend(HomeDescent descent, bool isLocked, Func<LinuxHeldDirectory, string, LinuxHeldDirectory?> next)
    {
        Stack<LinuxHeldDirectory> held = [];
        held.Push(OpenHome(descent, isLocked));
        try
        {
            foreach (var name in descent.Directories)
            {
                if (next(held.Peek(), name) is not { } child)
                {
                    DisposeAll(held);
                    return null;
                }

                held.Push(child);
                descent.Require(child.ReadStatus(), name);
            }

            return new HomeLocation(held.Peek().PathOf(descent.Name), [.. held]);
        }
        catch
        {
            DisposeAll(held);
            throw;
        }
    }

    private static void DisposeAll(Stack<LinuxHeldDirectory> held)
    {
        foreach (var directory in held)
        {
            directory.Dispose();
        }
    }
}
