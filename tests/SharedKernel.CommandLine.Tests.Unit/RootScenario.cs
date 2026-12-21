namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>A temporary working directory and the <c>--root</c> option that resolves against it.</summary>
internal sealed class RootScenario : IDisposable
{
    private readonly Testing.TemporaryDirectory workingDirectory = new();

    private RootScenario()
    {
        Option = new RootOption(workingDirectory.Path);
    }

    /// <summary>Gets the path of the working directory.</summary>
    public string WorkingDirectory => workingDirectory.Path;

    /// <summary>Gets the option under test, created over <see cref="WorkingDirectory"/>.</summary>
    public RootOption Option { get; }

    /// <summary>Starts with an empty working directory.</summary>
    public static RootScenario InEmptyDirectory() => new();

    /// <summary>Creates a directory named <paramref name="name"/> inside the working directory.</summary>
    /// <param name="name">The name of the directory.</param>
    public RootScenario WithDirectory(string name)
    {
        Directory.CreateDirectory(Path.Combine(WorkingDirectory, name));
        return this;
    }

    /// <summary>Creates an empty file named <paramref name="name"/> inside the working directory.</summary>
    /// <param name="name">The name of the file.</param>
    public RootScenario WithFile(string name)
    {
        File.WriteAllText(Path.Combine(WorkingDirectory, name), string.Empty);
        return this;
    }

    /// <summary>Deletes the working directory.</summary>
    public void Dispose() => workingDirectory.Dispose();
}
