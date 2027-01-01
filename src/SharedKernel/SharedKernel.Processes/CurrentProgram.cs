namespace SharedKernel.Processes;

/// <summary>Describes how the program of this process is started again.</summary>
public static class CurrentProgram
{
    /// <summary>
    /// Returns the command that starts the program of this process again: its own executable, or <c>dotnet</c> with the assembly of
    /// the program when <c>dotnet</c> runs it, as it does for a local tool.
    /// </summary>
    /// <param name="assemblyName">The name of the assembly of the program, without its extension.</param>
    /// <returns>The absolute path of the executable and the arguments that come before those of the program.</returns>
    /// <exception cref="ArgumentException"><paramref name="assemblyName"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="InvalidOperationException">The path of this program is unknown.</exception>
    public static IReadOnlyList<string> Command(string assemblyName) => Command(assemblyName, Environment.ProcessPath, AppContext.BaseDirectory);

    /// <summary>Returns the command for a program that runs as <paramref name="processPath"/> with its assemblies in <paramref name="directory"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="assemblyName"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="processPath"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<string> Command(string assemblyName, string? processPath, string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyName);
        if (processPath is null)
        {
            throw new InvalidOperationException("The path of this program is unknown.");
        }

        return DotnetStartInfo.IsDotnet(processPath) ? [processPath, Path.Combine(directory, assemblyName + ".dll")] : [processPath];
    }
}
