using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// Gives the test process the file mode mask of a build agent. The code under test refuses a directory that the group can write to, and
/// the tests create directories without naming a mode, so the mask of the shell that starts them would decide whether they pass.
/// </summary>
internal static partial class TestFileModeMask
{
    /// <summary>The mask: the group and others cannot write to a new file or directory.</summary>
    public const uint Mask = 0b000_010_010;

    /// <summary>Sets the mask before the first test of the assembly runs.</summary>
    [ModuleInitializer]
    public static void Set()
    {
        if (!OperatingSystem.IsWindows())
        {
            _ = SetMask(Mask);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "umask")]
    private static partial uint SetMask(uint mask);
}
