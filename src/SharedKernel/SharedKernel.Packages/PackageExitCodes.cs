namespace SharedKernel.Packages;

/// <summary>The exit codes of a command that compares the declared packages with a host.</summary>
public static class PackageExitCodes
{
    /// <summary>A setup step is pending, or a declared package is missing or at another version.</summary>
    public const int Differences = 1;

    /// <summary>The result cannot be known: the configuration is invalid, or a tool is missing or cannot be read.</summary>
    public const int Failure = 2;
}
