using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>Judges the variable names of a run and builds the environment of its program.</summary>
internal static class RunEnvironment
{
    private const string SearchPath = "PATH";

    // WHY: These variables make a loader, a runtime or a shell run other code, or they hold a credential of a forge or a key source of sops. The list
    // guards against mistakes and is no boundary, because no list can hold every variable of every program. DOTNET_ is not refused as a whole: it
    // also starts names such as DOTNET_ENVIRONMENT, which an application needs.
    private static readonly string[] RefusedNames =
    [
        "BASH_ENV", "ENV", "GCONV_PATH", "PYTHONPATH", "PYTHONSTARTUP", "PERL5LIB", "PERL5OPT", "RUBYLIB", "RUBYOPT", "NODE_PATH", "NODE_OPTIONS",
        "JAVA_TOOL_OPTIONS", "DOTNET_STARTUP_HOOKS", "DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE", "DOTNET_GCNAME", "DOTNET_GCPATH",
        "DOTNET_ENABLE_PROFILING", "DOTNET_DIAGNOSTICPORTS", "DOTNET_BUNDLE_EXTRACT_BASE_DIR", "GITEA_TOKEN", "GITLAB_TOKEN", "CI_JOB_TOKEN",
    ];

    private static readonly string[] RefusedPrefixes = ["LD_", "DYLD_", "CORECLR_", "DOTNET_PROFILER", "SOPS_", "ACTIONS_"];

    /// <summary>Gets the refused names, with <c>*</c> after a refused prefix.</summary>
    internal static IEnumerable<string> Refused => [.. ProcessEnvironment.ForgeTokenVariableNames, .. RefusedNames, .. RefusedPrefixes.Select(static prefix => prefix + "*")];

    /// <summary>Checks the names of the variables that hold the value and of those that the host passes on.</summary>
    /// <exception cref="InvalidOperationException">A name is invalid, used twice or refused.</exception>
    public static void CheckNames(RunSettings settings)
    {
        if (settings.VariableNames.Count == 0 || !settings.VariableNames.Concat(settings.PassedVariableNames).All(IsName))
        {
            throw new InvalidOperationException("A variable name needs letters, digits or '_', and does not start with a digit. Name at least one variable for the value.");
        }

        if (settings.VariableNames.Any(name => RunSettings.InheritedVariableNames.Contains(name, StringComparer.OrdinalIgnoreCase) || settings.PassedVariableNames.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A variable cannot hold both the value and the content that the host gives it.");
        }

        if (settings.VariableNames.Concat(settings.PassedVariableNames).FirstOrDefault(IsRefused) is { } refused)
        {
            throw new InvalidOperationException($"The program does not receive the variable {refused}: it changes which code runs, or it belongs to a forge or to sops.");
        }
    }

    /// <summary>Builds the environment with the rules of this platform for names.</summary>
    public static Dictionary<string, string> Create(RunSettings settings, string value) =>
        Create(settings, value, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    /// <summary>Builds the environment. Names that <paramref name="names"/> calls equal are one variable.</summary>
    internal static Dictionary<string, string> Create(RunSettings settings, string value, StringComparer names)
    {
        Dictionary<string, string> environment = new(names);
        foreach (var name in RunSettings.InheritedVariableNames.Concat(settings.PassedVariableNames))
        {
            if (settings.HostEnvironment.TryGetValue(name, out var held)
                && (names.Equals(name, SearchPath) ? AbsoluteDirectories(held) : held) is { } passed)
            {
                environment[name] = passed;
            }
        }

        foreach (var name in settings.VariableNames)
        {
            environment[name] = value;
        }

        return environment;
    }

    private static bool IsName(string name) =>
        name.Length is > 0 and <= 256 && !char.IsAsciiDigit(name[0]) && name.All(static character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private static bool IsRefused(string name) =>
        ProcessEnvironment.IsForgeTokenVariable(name)
        || RefusedNames.Contains(name, StringComparer.OrdinalIgnoreCase)
        || RefusedPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns the absolute directories, or <see langword="null"/> without one: an empty search path means the working directory.</summary>
    private static string? AbsoluteDirectories(string path)
    {
        var directories = string.Join(Path.PathSeparator, path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(Path.IsPathFullyQualified));
        return directories.Length > 0 ? directories : null;
    }
}
