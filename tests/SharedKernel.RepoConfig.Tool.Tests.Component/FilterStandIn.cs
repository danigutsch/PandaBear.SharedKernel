namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>A <c>git-filter-repo</c> that reports its last two arguments and refuses to run, so that a test needs no Python.</summary>
internal static class FilterStandIn
{
    /// <summary>Writes the program below <paramref name="directory"/> and returns a <c>PATH</c> that finds it first.</summary>
    public static async Task<string> Write(string directory, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var tools = Directory.CreateDirectory(Path.Combine(directory, "tools")).FullName;
        var program = Path.Combine(tools, "git-filter-repo");
        await File.WriteAllTextAsync(program, "#!/bin/sh\nif [ \"$1\" = --version ]; then echo stand-in; exit 0; fi\necho \"received $5 $6\" >&2\nexit 1\n", ct);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return tools + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
    }
}
