using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Checks and conversions that the readers share.</summary>
internal static class PackageReaderSupport
{
    private const int MaxDetailLength = 200;

    /// <summary>Returns <paramref name="path"/> after checking that it is an absolute path.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is not an absolute path.</exception>
    public static string RequireAbsolute(string path, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Path.IsPathFullyQualified(path) ? path : throw new ArgumentException("The path must be absolute.", parameterName);
    }

    /// <summary>Builds a package from text, or returns <see langword="null"/> when the name or version is invalid.</summary>
    public static InstalledPackage? TryCreate(string name, string version)
    {
        var packageName = PackageName.Create(name);
        var packageVersion = PackageVersion.Create(version);
        return packageName.IsSuccess && packageVersion.IsSuccess ? new InstalledPackage(packageName.Value, packageVersion.Value) : null;
    }

    /// <summary>Builds a read failure that names the tool and a line, and never repeats the output.</summary>
    public static Result<IReadOnlyList<InstalledPackage>> Failure(string message) => Result.Error<IReadOnlyList<InstalledPackage>>(message);

    /// <summary>
    /// Runs a tool. A tool that cannot start, runs too long, writes too much, or exits with a non-zero code is a failure
    /// message, never an exception; cancellation by the caller still propagates.
    /// </summary>
    public static async Task<(ProcessOutput? Output, string? Failure)> Run(
        IProcessRunner runner,
        string executable,
        string tool,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) =>
        await Run(runner, CreateStartInfo(executable, arguments), tool, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs a tool as <paramref name="startInfo"/> describes it, with the same failures.</summary>
    public static async Task<(ProcessOutput? Output, string? Failure)> Run(
        IProcessRunner runner, ProcessStartInfo startInfo, string tool, CancellationToken cancellationToken)
    {
        ProcessOutput output;
        try
        {
            output = await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            return (null, $"{tool} could not run: {exception.Message}");
        }

        return output.ExitCode == 0 ? (output, null) : (null, Failed(tool, output.ExitCode, output.StandardError));
    }

    /// <summary>Describes a tool that exited with a non-zero code, with the first line of its error output.</summary>
    public static string Failed(string tool, int exitCode, string standardError) =>
        $"{tool} failed with exit code {exitCode}.{Detail(standardError)}";

    /// <summary>
    /// Describes a tool run from an absolute path without a shell, with redirected streams and an empty standard input, in
    /// the invariant locale, so the tool prints its tables and messages in English, and without the forge tokens of the caller.
    /// </summary>
    public static ProcessStartInfo CreateStartInfo(string executable, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo startInfo = new(executable)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        };
        // WHY: LC_ALL wins over the others, and LANGUAGE would override LC_MESSAGES.
        startInfo.Environment["LC_ALL"] = "C";
        startInfo.Environment["LC_MESSAGES"] = "C";
        startInfo.Environment["LANG"] = "C";
        startInfo.Environment.Remove("LANGUAGE");
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    /// <summary>Orders the packages by name and fails when one name appears twice, because a plan cannot tell which entry is meant.</summary>
    public static Result<IReadOnlyList<InstalledPackage>> Finish(string tool, List<InstalledPackage> packages)
    {
        HashSet<PackageName> seen = [];
        foreach (var package in packages)
        {
            if (!seen.Add(package.Name))
            {
                return Failure($"{tool} listed {package.Name} more than once; remove the extra installation, branch, or entry, because a plan cannot tell which one is meant.");
            }
        }

        return Result.Ok<IReadOnlyList<InstalledPackage>>([.. packages.OrderBy(static p => p.Name.Value, StringComparer.Ordinal)]);
    }

    // The first non-blank line of the tool's error output, without control characters and cut to a safe length.
    private static string Detail(string standardError)
    {
        var line = standardError.Split('\n').Select(static l => l.Trim()).FirstOrDefault(static l => l.Length > 0);
        if (line is null)
        {
            return string.Empty;
        }

        StringBuilder clean = new();
        foreach (var character in line.Take(MaxDetailLength))
        {
            clean.Append(char.IsControl(character) ? ' ' : character);
        }

        return $" {clean}";
    }
}
