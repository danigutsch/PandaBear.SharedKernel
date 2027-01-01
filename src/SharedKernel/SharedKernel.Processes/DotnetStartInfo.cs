using System.Diagnostics;

namespace SharedKernel.Processes;

/// <summary>
/// Describes a <c>dotnet</c> run that leaves no process behind: the absolute executable from an absolute <c>PATH</c>
/// directory, the arguments one by one without a shell, both output streams redirected, and an environment in which a build
/// starts no MSBuild server and no MSBuild worker that outlives it.
/// </summary>
public static class DotnetStartInfo
{
    private const string Program = "dotnet";

    /// <summary>Describes a <c>dotnet</c> run with the variables of <see cref="ProcessEnvironment.DisableBuildServers"/>.</summary>
    /// <param name="workingDirectory">The directory that <c>dotnet</c> starts in; it is made absolute.</param>
    /// <param name="arguments">The arguments, passed one by one.</param>
    /// <returns>The start information, which the caller may adjust.</returns>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No absolute <c>PATH</c> directory contains <c>dotnet</c>.</exception>
    public static ProcessStartInfo Create(string workingDirectory, IEnumerable<string> arguments)
    {
        var startInfo = Describe(workingDirectory, arguments);
        ProcessEnvironment.DisableBuildServers(startInfo);
        return startInfo;
    }

    /// <summary>
    /// Describes a <c>dotnet</c> run that builds many projects, with the variables of
    /// <see cref="ProcessEnvironment.DisableMSBuildServers"/>. The compiler server stays available, because it saves the
    /// start of a compiler for each project. All builds of a user share that one process, which ends after a time without work.
    /// </summary>
    /// <param name="workingDirectory">The directory that <c>dotnet</c> starts in; it is made absolute.</param>
    /// <param name="arguments">The arguments, passed one by one.</param>
    /// <returns>The start information, which the caller may adjust.</returns>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No absolute <c>PATH</c> directory contains <c>dotnet</c>.</exception>
    public static ProcessStartInfo CreateWithCompilerServer(string workingDirectory, IEnumerable<string> arguments)
    {
        var startInfo = Describe(workingDirectory, arguments);
        ProcessEnvironment.DisableMSBuildServers(startInfo);
        return startInfo;
    }

    /// <summary>Returns whether a program name or path names <c>dotnet</c>, so a runner of any program can apply the variables to it.</summary>
    /// <param name="fileName">The name or path of a program.</param>
    /// <returns><see langword="true"/> for <c>dotnet</c> and <c>dotnet.exe</c> in any directory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> is <see langword="null"/>.</exception>
    public static bool IsDotnet(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var name = Path.GetFileName(fileName);
        return name.Equals(Program, StringComparison.Ordinal) || name.Equals(Program + ".exe", StringComparison.OrdinalIgnoreCase);
    }

    private static ProcessStartInfo Describe(string workingDirectory, IEnumerable<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentNullException.ThrowIfNull(arguments);
        return new(PathExecutableResolver.Default.Resolve(Program), arguments)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetFullPath(workingDirectory),
        };
    }
}
