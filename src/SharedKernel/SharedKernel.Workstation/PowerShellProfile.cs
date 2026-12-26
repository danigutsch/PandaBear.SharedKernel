using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Plans a managed script below the home directory, and the one line that runs it in the profile that PowerShell names. Everything else in
/// the profile stays as it is.
/// </summary>
/// <param name="program">Names the profile and parses the installed one.</param>
/// <param name="note">Receives what the user should know.</param>
internal sealed class PowerShellProfile(PowerShellProgram program, Action<string> note)
{
    private const string FileName = "Microsoft.PowerShell_profile.ps1";
    private const string DirectoryName = "PowerShell";

    /// <summary>Gets whether PowerShell names the profile of the account with this home directory.</summary>
    /// <remarks>Windows tells every program the documents of the account, also for a trial with another home directory.</remarks>
    public Func<string, bool> IsAsked { get; init; } = static home =>
        !OperatingSystem.IsWindows() || IsSame(home, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>Returns why a target cannot be the managed script, or <see langword="null"/>.</summary>
    public static string? TargetProblem(string target) =>
        target.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) && !target.Split('/').Contains("Documents", StringComparer.OrdinalIgnoreCase)
            ? null
            : "must have a target that ends with .ps1 and is not below a directory named Documents, which Windows can redirect.";

    /// <summary>Returns the changes of the managed script and of the profile.</summary>
    /// <param name="script">The way to the managed script.</param>
    /// <param name="source">The content of the script.</param>
    /// <param name="cancellationToken">Cancels the questions to PowerShell.</param>
    /// <exception cref="InvalidOperationException">The profile cannot be changed safely.</exception>
    public async Task<IReadOnlyList<PlannedChange?>> Plan(HomeDescent script, ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var installed = await HomeWrite.Observe(script, cancellationToken).ConfigureAwait(false);
        var content = new HomeWrite(script, installed, source, HomeFileAccess.Readable).Plan();
        if (program.Executable is null)
        {
            note($"PowerShell 7 is not installed, so the profile was not checked for a line that runs {script.Target}.");
            return [content];
        }

        if (!IsAsked(script.Home))
        {
            note($"PowerShell names the profile of another home directory, so no profile was checked for a line that runs {script.Target}.");
            return [content];
        }

        var path = script.Target.ResolveUnder(script.Home);
        var profile = Validated(script.Home, await program.Profile(cancellationToken).ConfigureAwait(false));
        return IsSame(path, profile)
            ? throw new InvalidOperationException("The target is the profile itself. Choose another file, which the profile then runs.")
            : [content, await PlanLine(Descent(script.Home, profile), path, profile, cancellationToken).ConfigureAwait(false)];
    }

    /// <summary>Returns the statement that runs a script. PowerShell also takes the typographic quotation marks as single ones.</summary>
    public static string Source(string path)
    {
        StringBuilder statement = new(". '");
        foreach (var character in path)
        {
            statement.Append(character is '\'' or '\u2018' or '\u2019' or '\u201a' or '\u201b' ? "'" : string.Empty).Append(character);
        }

        return statement.Append('\'').ToString();
    }

    private static bool IsProfile(string? directory, string? name) =>
        string.Equals(name, FileName, StringComparison.OrdinalIgnoreCase) && string.Equals(directory, DirectoryName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns a path with <c>/</c> separators. Elsewhere than on Windows a backslash is a part of a name.</summary>
    private static string Slashed(string path) => OperatingSystem.IsWindows() ? path.Replace('\\', '/') : path;

    private static bool IsSame(string first, string second) => PathIdentity.AreSame(Slashed(first), Slashed(second), ignoresCase: !OperatingSystem.IsLinux());

    private static bool IsBelow(string home, string path) => path.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    /// <summary>Checks the path that PowerShell reported, because nothing else limits where the line goes.</summary>
    private static string Validated(string home, string path)
    {
        if (!Path.IsPathFullyQualified(path)
            || path.Any(char.IsControl)
            || (!OperatingSystem.IsWindows() && path.Contains('\\', StringComparison.Ordinal))
            || Path.GetFullPath(path) != path
            || !IsProfile(Path.GetFileName(Path.GetDirectoryName(path)), Path.GetFileName(path)))
        {
            throw new InvalidOperationException($"PowerShell named a file as the profile of the user that is not {DirectoryName}/{FileName} in an absolute directory.");
        }

        // WHY: The way below the home directory is checked again when the file is read and written.
        for (var parent = IsBelow(home, path) ? null : Directory.GetParent(path); parent is not null; parent = parent.Parent)
        {
            if (parent.LinkTarget is not null)
            {
                throw new InvalidOperationException($"{parent.FullName} on the way to the profile is a symbolic link, which is not followed.");
            }
        }

        return path;
    }

    /// <summary>Returns the way to the profile: from the home directory, or from the directory above that of PowerShell.</summary>
    private static HomeDescent Descent(string home, string path)
    {
        var start = IsBelow(home, path) ? home : Path.GetDirectoryName(Path.GetDirectoryName(path))!;
        return new HomeDescent(start, RepositoryPath.Parse(Slashed(Path.GetRelativePath(start, path))), AllowsGroupWrite: true);
    }

    private async Task<PlannedChange?> PlanLine(HomeDescent descent, string script, string path, CancellationToken cancellationToken)
    {
        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        var profile = ProfileText.Parse(installed is null ? default : installed.Content.Span);
        var syntax = await Read(profile.Text, cancellationToken).ConfigureAwait(false);
        if (Runs(syntax, script))
        {
            return null;
        }

        var text = profile.Insert(Source(script), syntax.Stop);
        await RequireLine(text, script, cancellationToken).ConfigureAwait(false);
        note($"{path} gets one line that runs {script}.");
        return new HomeWrite(descent, installed, profile.Encode(text), HomeFileAccess.Kept).Plan();
    }

    /// <summary>Checks that the next run finds the line, so that it is never added twice.</summary>
    private async Task RequireLine(string text, string script, CancellationToken cancellationToken)
    {
        try
        {
            if (Runs(await Read(text, cancellationToken).ConfigureAwait(false), script))
            {
                return;
            }
        }
        catch (InvalidOperationException)
        {
            // WHY: The message is about an installed profile, and this one is not installed.
        }

        throw new InvalidOperationException($"The line does not fit into the profile. Add it yourself: {Source(script)}");
    }

    private async Task<PowerShellSyntax> Read(string text, CancellationToken cancellationToken) =>
        text.Length == 0 ? PowerShellSyntax.Empty : await program.Read(text, cancellationToken).ConfigureAwait(false);

    /// <summary>Reports whether a script runs another one. A path that is not absolute depends on the current directory and never counts.</summary>
    private static bool Runs(PowerShellSyntax syntax, string script) => syntax.Sources.Any(source => Path.IsPathFullyQualified(source) && IsSame(source, script));
}
