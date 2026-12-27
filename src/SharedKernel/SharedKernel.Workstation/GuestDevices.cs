using System.Globalization;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Checks the block devices that root is about to use, by the numbers that the kernel gives them.</summary>
/// <param name="programs">Runs the programs.</param>
internal sealed class GuestDevices(GuestPrograms programs)
{
    private const string Mounts = "/proc/self/mountinfo";

    /// <summary>Checks that a path leads to a block device that nothing uses and that has no signature, because what comes next overwrites it.</summary>
    /// <exception cref="InvalidOperationException">It is something else, or the state of the device cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The host does not run Linux.</exception>
    public async Task RequireFree(string device, CancellationToken cancellationToken)
    {
        const string Kept = "so nothing was written to it.";
        var number = await Number(device, cancellationToken).ConfigureAwait(false);
        if (Related(device, number, "holders") is [var holder, ..])
        {
            throw new InvalidOperationException($"{device} is used by {UntrustedText.Shown(Path.GetFileName(holder))}, {Kept}");
        }

        var mounts = await Text(Path.Join(programs.SystemRoot, Mounts), cancellationToken).ConfigureAwait(false);
        if (mounts.Split('\n').Any(line => line.Split(' ') is [_, _, var mounted, ..] && mounted == number))
        {
            throw new InvalidOperationException($"{device} is mounted, {Kept}");
        }

        await programs.RequireBlank(device, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reports whether an unlocked device lies on another device and on nothing else.</summary>
    /// <exception cref="InvalidOperationException">The state of a device cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The host does not run Linux.</exception>
    public async Task<bool> IsOn(string unlocked, string device, CancellationToken cancellationToken)
    {
        var below = Related(unlocked, await Number(unlocked, cancellationToken).ConfigureAwait(false), "slaves");
        if (below is not [var only])
        {
            return false;
        }

        var actual = await Text(Path.Join(only, "dev"), cancellationToken).ConfigureAwait(false);
        var expected = await Number(device, cancellationToken).ConfigureAwait(false);
        return actual.Trim() == expected;
    }

    private static async Task<string> Text(string path, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("This step needs Linux.");
        }

        var content = await InstalledFile.ReadContent(path, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(content.Span);
    }

    private async Task<string> Number(string device, CancellationToken cancellationToken)
    {
        var status = await programs.Answer($"The check of {device}", ["/usr/bin/stat", "--dereference", "--format=%F:%t:%T", "--", device], cancellationToken).ConfigureAwait(false);
        return status.Trim().Split(':') is ["block special file", var major, var minor] && TryRead(major, out var first) && TryRead(minor, out var second)
            ? string.Create(CultureInfo.InvariantCulture, $"{first}:{second}")
            : throw new InvalidOperationException($"{device} is not a block device.");
    }

    // WHY: stat prints both numbers in hexadecimal form.
    private static bool TryRead(string text, out uint number) => uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);

    private string[] Related(string device, string number, string relation)
    {
        var directory = Path.Join(programs.SystemRoot, "/sys/dev/block/", number, relation);
        return Directory.Exists(directory)
            ? Directory.GetFileSystemEntries(directory)
            : throw new InvalidOperationException($"The kernel does not say what uses {device}.");
    }
}
