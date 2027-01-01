using System.Diagnostics;
using System.Text;

namespace SharedKernel.Testing.Packaging;

/// <summary>
/// Runs focused dotnet CLI commands for package-consumption tests.
/// </summary>
public static class DotNetCli
{
    private static readonly string PackLockPath = Path.Combine(Path.GetTempPath(), "sharedkernel-package-consumption-pack.lock");

    /// <summary>
    /// Packs a repository project into a feed directory using fixture-owned build outputs.
    /// </summary>
    /// <remarks>
    /// The machine-wide lock serializes nested feed builds from parallel test modules.
    /// The packs keep their fixture layout when the tests run in a development container.
    /// </remarks>
    /// <param name="repositoryRoot">The working directory used for the command.</param>
    /// <param name="projectPath">The project to pack.</param>
    /// <param name="packageVersion">The version assigned to the package.</param>
    /// <param name="feedPath">The output directory that receives the package.</param>
    /// <param name="artifactsPath">The fixture-owned directory for build and compiler inventory files.</param>
    /// <returns>The combined standard output and error text.</returns>
    public static async Task<string> Pack(
        string repositoryRoot, string projectPath, string packageVersion, string feedPath, string artifactsPath)
    {
        await using var packLock = await AcquirePackLock().ConfigureAwait(false);
        return await Run(
                repositoryRoot,
                "pack",
                projectPath,
                "-c",
                "Release",
                "--artifacts-path",
                artifactsPath,
                "-p:REMOTE_CONTAINERS=false",
                "-p:GovernedLiteralInputsRoot=" + Path.Combine(artifactsPath, "governed-literals"),
                "-p:PackageVersion=" + packageVersion,
                "-o",
                feedPath,
                "--nologo")
            .ConfigureAwait(false);
    }

    private static async Task<FileStream> AcquirePackLock()
    {
        while (true)
        {
            try
            {
                return new FileStream(PackLockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                // WHY: Backoff: another test process holds the pack lock, and a file lock has no release signal to wait for.
                await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Executes a dotnet CLI command and throws when the command fails.
    /// </summary>
    /// <param name="workingDirectory">The working directory used for the command.</param>
    /// <param name="arguments">The arguments passed to dotnet.</param>
    /// <returns>The combined standard output and error text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The command did not start or returned an error.</exception>
    public static async Task<string> Run(string workingDirectory, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        var outputBuilder = new StringBuilder();
        process.OutputDataReceived += (_, eventArgs) =>
        {
            if (eventArgs.Data is not null)
            {
                outputBuilder.AppendLine(eventArgs.Data);
            }
        };
        process.ErrorDataReceived += (_, eventArgs) =>
        {
            if (eventArgs.Data is not null)
            {
                outputBuilder.AppendLine(eventArgs.Data);
            }
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("Failed to start dotnet process.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync().ConfigureAwait(false);

        var output = outputBuilder.ToString();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"dotnet {string.Join(' ', arguments)} failed with exit code {process.ExitCode}.{Environment.NewLine}{output}");
        }

        return output;
    }
}
