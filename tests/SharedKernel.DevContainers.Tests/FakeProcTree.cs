using System.Globalization;

namespace SharedKernel.DevContainers.Tests;

/// <summary>Writes processes into a fake proc tree the way procfs presents them.</summary>
internal static class FakeProcTree
{
    /// <summary>Adds a process with its command name, NUL-separated environment and command line.</summary>
    /// <param name="procRoot">The fake proc root.</param>
    /// <param name="pid">The process identifier.</param>
    /// <param name="name">The command name that <c>comm</c> reports.</param>
    /// <param name="environment">The environment entries, as <c>NAME=value</c>.</param>
    /// <param name="arguments">The command line.</param>
    internal static void AddProcess(string procRoot, int pid, string name, string[] environment, string[] arguments)
    {
        var process = Directory.CreateDirectory(Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture))).FullName;
        File.WriteAllText(Path.Combine(process, "comm"), name + "\n");
        File.WriteAllText(Path.Combine(process, "environ"), string.Concat(environment.Select(static entry => entry + "\0")));
        File.WriteAllText(Path.Combine(process, "cmdline"), string.Concat(arguments.Select(static argument => argument + "\0")));
    }
}
