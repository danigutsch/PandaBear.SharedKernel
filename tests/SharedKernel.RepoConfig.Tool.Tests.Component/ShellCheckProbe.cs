namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Reports whether <c>shellcheck</c> is on <c>PATH</c>.</summary>
internal static class ShellCheckProbe
{
    /// <summary>Gets a value indicating whether a <c>PATH</c> directory holds <c>shellcheck</c>.</summary>
    public static bool IsAvailable => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Any(static directory => File.Exists(Path.Combine(directory, "shellcheck")));
}
