using System.Diagnostics;

namespace SharedKernel.Processes.OpenSsh;

/// <summary>Preserves the argument vector when OpenSSH passes a command to the remote POSIX login shell.</summary>
internal static class GuestCommand
{
    /// <summary>Encodes one executable, its working directory and its arguments.</summary>
    /// <exception cref="ArgumentException">The input cannot represent a separate-argument Linux process.</exception>
    internal static string Format(ProcessStartInfo startInfo, bool useSudo)
    {
        if (!Absolute(startInfo.FileName) || startInfo.Arguments.Length != 0 || startInfo.UseShellExecute
            || (startInfo.WorkingDirectory.Length > 0 && !Absolute(startInfo.WorkingDirectory)))
        {
            throw new ArgumentException("Guest processes require absolute POSIX paths and individual arguments.");
        }

        List<string> arguments = [];
        if (useSudo)
        {
            arguments.AddRange(["/usr/bin/sudo", "-n", "--"]);
        }

        arguments.Add("/usr/bin/env");
        if (startInfo.WorkingDirectory.Length > 0)
        {
            arguments.Add("--chdir=" + startInfo.WorkingDirectory);
        }

        arguments.Add("LC_ALL=C");
        if (startInfo.Environment.TryGetValue("DEBIAN_FRONTEND", out var frontend) && frontend == "noninteractive")
        {
            arguments.Add("DEBIAN_FRONTEND=noninteractive");
        }

        arguments.Add(startInfo.FileName);
        arguments.AddRange(startInfo.ArgumentList);
        return "exec " + string.Join(" ", arguments.Select(Quote));
    }

    private static bool Absolute(string path) => path.Length > 0 && path[0] == '/' && !path.Contains('\0', StringComparison.Ordinal);

    private static string Quote(string value) => value.Contains('\0', StringComparison.Ordinal)
        ? throw new ArgumentException("A guest process argument cannot contain NUL.")
        : "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
