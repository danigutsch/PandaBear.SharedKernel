using System.Diagnostics;

namespace SharedKernel.Processes;

/// <summary>
/// Removes inherited environment variables from a child process, so that a value the host holds, such as a token or a
/// variable that redirects Git, does not reach the child.
/// </summary>
public static class ProcessEnvironment
{
    /// <summary>
    /// Gets the names of the variables that hold a forge token: <c>GH_TOKEN</c> and <c>GITHUB_TOKEN</c>, which
    /// <see href="https://cli.github.com/manual/gh_help_environment">gh</see> reads for <c>github.com</c>;
    /// <c>FORGEJO_TOKEN</c>, which <see href="https://forgejo.org/docs/latest/user/actions/reference/">Forgejo Actions</see>
    /// sets; and <c>GH_ENTERPRISE_TOKEN</c> and <c>GITHUB_ENTERPRISE_TOKEN</c>, which gh reads for a GitHub Enterprise
    /// Server host.
    /// </summary>
    public static IReadOnlyList<string> ForgeTokenVariableNames { get; } =
        ["GH_TOKEN", "GITHUB_TOKEN", "FORGEJO_TOKEN", "GH_ENTERPRISE_TOKEN", "GITHUB_ENTERPRISE_TOKEN"];

    /// <summary>
    /// Gets the variables that keep a .NET build from leaving a process behind, with their values:
    /// <c>UseSharedCompilation=false</c>, which MSBuild reads as a property, so the compiler runs without the
    /// <c>VBCSCompiler</c> server; <c>MSBUILDDISABLENODEREUSE=1</c>, so MSBuild worker nodes exit with their build; and
    /// <c>DOTNET_CLI_USE_MSBUILD_SERVER=false</c>, so the .NET CLI starts no MSBuild server. See
    /// <see href="https://learn.microsoft.com/dotnet/core/tools/dotnet-build-server">dotnet build-server</see>. A project
    /// that sets <c>UseSharedCompilation</c> itself overrides the first one.
    /// </summary>
    public static IReadOnlyDictionary<string, string> BuildServerOptOut { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["UseSharedCompilation"] = "false",
        ["MSBUILDDISABLENODEREUSE"] = "1",
        ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "false",
    }.AsReadOnly();

    /// <summary>
    /// Gets the variables of <see cref="BuildServerOptOut"/> that concern MSBuild, with their values. The compiler server is
    /// not among them.
    /// </summary>
    public static IReadOnlyDictionary<string, string> MSBuildServerOptOut { get; } =
        BuildServerOptOut.Where(static variable => variable.Key != "UseSharedCompilation")
            .ToDictionary(StringComparer.Ordinal).AsReadOnly();

    /// <summary>
    /// Reports whether <paramref name="name"/> is one of <see cref="ForgeTokenVariableNames"/>, compared without regard to
    /// case.
    /// </summary>
    /// <param name="name">An environment variable name, such as one a configuration file asks to set for a child process.</param>
    /// <returns><see langword="true"/> for a forge token variable in any case.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public static bool IsForgeTokenVariable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return ForgeTokenVariableNames.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Removes every variable of <see cref="ForgeTokenVariableNames"/>, in any case, from the environment that
    /// <paramref name="startInfo"/> gives the child, so a child that needs no forge access never receives a token of the
    /// host, whichever forge it came from.
    /// </summary>
    /// <param name="startInfo">The start information of a child process.</param>
    /// <exception cref="ArgumentNullException"><paramref name="startInfo"/> is <see langword="null"/>.</exception>
    public static void RemoveForgeTokens(ProcessStartInfo startInfo) => Remove(startInfo, ForgeTokenVariableNames);

    /// <summary>
    /// Removes every variable named in <paramref name="names"/>, compared without regard to case, from the environment
    /// that <paramref name="startInfo"/> gives the child.
    /// </summary>
    /// <param name="startInfo">The start information of a child process.</param>
    /// <param name="names">The variable names to remove.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Remove(ProcessStartInfo startInfo, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        ArgumentNullException.ThrowIfNull(names);
        var removed = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        RemoveWhere(startInfo, removed.Contains);
    }

    /// <summary>
    /// Sets every variable of <see cref="BuildServerOptOut"/> in the environment that <paramref name="startInfo"/> gives the
    /// child, replacing a value it inherited in any case, so a child that builds .NET code leaves no compiler server, MSBuild
    /// node or MSBuild server running after it exits.
    /// </summary>
    /// <param name="startInfo">The start information of a child process.</param>
    /// <exception cref="ArgumentNullException"><paramref name="startInfo"/> is <see langword="null"/>.</exception>
    public static void DisableBuildServers(ProcessStartInfo startInfo) => Replace(startInfo, BuildServerOptOut);

    /// <summary>
    /// Sets every variable of <see cref="MSBuildServerOptOut"/> as <see cref="DisableBuildServers"/> does, for a child that
    /// builds many projects and is faster with the compiler server.
    /// </summary>
    /// <param name="startInfo">The start information of a child process.</param>
    /// <exception cref="ArgumentNullException"><paramref name="startInfo"/> is <see langword="null"/>.</exception>
    public static void DisableMSBuildServers(ProcessStartInfo startInfo) => Replace(startInfo, MSBuildServerOptOut);

    /// <summary>
    /// Removes every <c>GIT_*</c> variable, in any case, from the environment that <paramref name="startInfo"/> gives the
    /// child. Variables such as <c>GIT_DIR</c>, <c>GIT_INDEX_FILE</c>, or <c>GIT_CONFIG_*</c> would otherwise point Git at
    /// another repository, index, or configuration.
    /// </summary>
    /// <param name="startInfo">The start information of a Git process.</param>
    /// <exception cref="ArgumentNullException"><paramref name="startInfo"/> is <see langword="null"/>.</exception>
    public static void RemoveGitVariables(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        RemoveWhere(startInfo, static name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase));
    }

    private static void Replace(ProcessStartInfo startInfo, IReadOnlyDictionary<string, string> variables)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        Remove(startInfo, variables.Keys);
        foreach (var (name, value) in variables)
        {
            startInfo.Environment[name] = value;
        }
    }

    private static void RemoveWhere(ProcessStartInfo startInfo, Func<string, bool> predicate)
    {
        foreach (var name in startInfo.Environment.Keys.Where(predicate).ToArray())
        {
            startInfo.Environment.Remove(name);
        }
    }
}
