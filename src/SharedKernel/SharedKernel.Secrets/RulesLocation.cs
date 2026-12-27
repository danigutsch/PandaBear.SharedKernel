namespace SharedKernel.Secrets;

/// <summary>Finds the root that holds the creation rules of an operation.</summary>
internal static class RulesLocation
{
    /// <summary>Returns the root of the rules, which is the root of the encrypted files unless the settings name one.</summary>
    /// <exception cref="InvalidOperationException">The named root is not an absolute path. An empty one would mean the working directory.</exception>
    public static string Resolve(string root, string? rulesRoot) => rulesRoot switch
    {
        null => root,
        _ when Path.IsPathFullyQualified(rulesRoot) => rulesRoot,
        _ => throw new InvalidOperationException("The root of the rules must be an absolute path."),
    };
}
