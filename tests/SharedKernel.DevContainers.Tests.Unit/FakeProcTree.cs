using System.Globalization;

namespace SharedKernel.DevContainers.Tests.Unit;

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

    /// <summary>Adds an aardvark-dns daemon of user 1000 that uses the DNS directory below a run root, and the self status it is compared with.</summary>
    /// <param name="procRoot">The fake proc root.</param>
    /// <param name="pid">The process identifier.</param>
    /// <param name="runRoot">The engine run root.</param>
    /// <returns>The daemon's configuration directory.</returns>
    internal static string AddDnsServer(string procRoot, int pid, string runRoot)
    {
        var configuration = Directory.CreateDirectory(Path.Combine(runRoot, "networks", "aardvark-dns")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(procRoot, "self"));
        File.WriteAllText(Path.Combine(procRoot, "self", "status"), "Name:\ttest\nUid:\t1000\t1000\t1000\t1000\n");
        AddProcess(procRoot, pid, "aardvark-dns", [], ["/usr/lib/podman/aardvark-dns", "--config", configuration, "-p", "53", "run"]);
        var process = Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(Path.Combine(process, "status"), "Name:\taardvark-dns\nUid:\t1000\t1000\t1000\t1000\n");
        File.WriteAllText(Path.Combine(process, "stat"), $"{pid} (aardvark-dns) S {string.Join(' ', Enumerable.Repeat("0", 18))} 4242 0 0\n");
        return configuration;
    }
}
