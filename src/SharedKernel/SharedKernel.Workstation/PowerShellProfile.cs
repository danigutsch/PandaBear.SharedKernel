using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Plans the managed block in a profile below the home directory. When PowerShell reads another file as the profile, for example because
/// the documents of the account are redirected, that file gets one line that runs the managed one.
/// </summary>
/// <param name="program">Names the profile and parses the installed ones.</param>
/// <param name="markers">The comments around the block.</param>
/// <param name="note">Receives what the user should know.</param>
internal sealed class PowerShellProfile(PowerShellProgram program, PowerShellDeclaration markers, Action<string> note)
{
    private const string FileName = "Microsoft.PowerShell_profile.ps1";
    private const string DirectoryName = "PowerShell";

    /// <summary>Gets whether PowerShell is asked for the profile. Otherwise it is the managed file.</summary>
    /// <remarks>Windows tells every program the documents of the account, also for a trial with another home directory.</remarks>
    public Func<string, bool> IsAsked { get; init; } = static home =>
        !OperatingSystem.IsWindows() || IsSame(home, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>Returns why a target cannot be the profile, or <see langword="null"/>.</summary>
    public static string? TargetProblem(string target) =>
        target.Split('/') is [.., var directory, var name] && IsProfile(directory, name) ? null : $"must have a target that ends with {DirectoryName}/{FileName}.";

    /// <summary>Returns the changes of the managed file and of the file that PowerShell reads.</summary>
    /// <param name="managed">The way to the managed file.</param>
    /// <param name="source">The content of the block.</param>
    /// <param name="cancellationToken">Cancels the questions to PowerShell.</param>
    /// <exception cref="InvalidOperationException">A profile cannot be changed safely.</exception>
    public async Task<IReadOnlyList<PlannedChange?>> Plan(HomeDescent managed, ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        if (program.Executable is null)
        {
            note($"PowerShell 7 is not installed, so {managed.Target} was not checked.");
            return [];
        }

        ProfileBlock block = new(markers, TemplateText.Decode(source.Span));
        var path = managed.Target.ResolveUnder(managed.Home);
        var reported = IsAsked(managed.Home) ? Validated(managed.Home, await program.Profile(cancellationToken).ConfigureAwait(false)) : path;
        var first = await PlanBlock(managed, block, path, reported, cancellationToken).ConfigureAwait(false);
        return IsSame(path, reported) ? [first] : [first, await PlanLine(Descent(managed.Home, reported), path, reported, cancellationToken).ConfigureAwait(false)];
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

    private static bool IsSame(string first, string second) =>
        string.Equals(Slashed(first), Slashed(second), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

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

    /// <summary>Returns the way to the reported profile: from the home directory, or from the directory above that of PowerShell.</summary>
    private static HomeDescent Descent(string home, string path)
    {
        var start = IsBelow(home, path) ? home : Path.GetDirectoryName(Path.GetDirectoryName(path))!;
        return new HomeDescent(start, RepositoryPath.Parse(Slashed(Path.GetRelativePath(start, path))), AllowsGroupWrite: true);
    }

    private static PlannedChange? Change(HomeDescent descent, InstalledFile? installed, ProfileText profile, string text)
    {
        // WHY: The installed bytes stay as they are when the text is right.
        var content = text == profile.Text && installed is not null ? installed.Content : profile.Encode(text);
        return new HomeWrite(descent, installed, content, HomeFileAccess.Kept).Plan();
    }

    private static ProfileText Parse(InstalledFile? installed) => ProfileText.Parse(installed is null ? default : installed.Content.Span);

    private async Task<PowerShellSyntax> Read(string text, IReadOnlyList<int> offsets, string self, string other, CancellationToken cancellationToken)
    {
        if (text.Length == 0)
        {
            return PowerShellSyntax.Empty;
        }

        var syntax = await program.Read(new PowerShellQuery(text, offsets, [Slashed(self), Slashed(other)]), cancellationToken).ConfigureAwait(false);
        return syntax.Sources.Contains(0) ? throw new InvalidOperationException($"{self} runs itself. Remove that line first.") : syntax;
    }

    private async Task<PlannedChange?> PlanBlock(HomeDescent descent, ProfileBlock block, string path, string reported, CancellationToken cancellationToken)
    {
        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        var profile = Parse(installed);
        var syntax = await Read(profile.Text, block.Candidates(profile.Text), path, reported, cancellationToken).ConfigureAwait(false);
        if (syntax.Sources.Contains(1))
        {
            throw new InvalidOperationException($"{path} runs {reported}, which would run it again. Remove that line first.");
        }

        var text = block.Update(profile, syntax);
        if (text != profile.Text)
        {
            await RequireUsable(block, profile.With(text), path, reported, cancellationToken).ConfigureAwait(false);
        }

        return Change(descent, installed, profile, text);
    }

    /// <summary>Checks that the next run finds the block again, and that the block neither breaks the profile nor ends it early.</summary>
    private async Task RequireUsable(ProfileBlock block, ProfileText result, string path, string reported, CancellationToken cancellationToken)
    {
        try
        {
            var syntax = await Read(result.Text, block.Candidates(result.Text), path, reported, cancellationToken).ConfigureAwait(false);
            if (syntax.Sources.Count == 0 && block.Update(result, syntax) == result.Text)
            {
                return;
            }
        }
        catch (InvalidOperationException)
        {
            // WHY: The messages are about an installed profile, and this one is not installed.
        }

        throw new InvalidOperationException(
            "The source does not fit into the profile. PowerShell must be able to parse the result, and the source must have no marker line, no statement that ends the script, and no line that runs the profile.");
    }

    private async Task<PlannedChange?> PlanLine(HomeDescent descent, string managed, string path, CancellationToken cancellationToken)
    {
        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        var profile = Parse(installed);
        var syntax = await Read(profile.Text, [], path, managed, cancellationToken).ConfigureAwait(false);
        if (syntax.Sources.Contains(1))
        {
            return Change(descent, installed, profile, profile.Text);
        }

        if (profile.Text.Length != 0)
        {
            note($"{path} keeps its content and gets a line that runs the managed profile. Review it for settings that are there twice.");
        }

        return Change(descent, installed, profile, profile.Insert(Source(managed), syntax.Stop));
    }
}
