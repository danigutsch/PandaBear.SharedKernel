using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Keeps the vendor apt repositories, their signing keys, and the package index as declared.</summary>
/// <param name="sources">The declared repositories.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="privileged">Runs programs through <c>sudo</c>.</param>
/// <param name="repositoryRoot">The absolute directory that key files are relative to.</param>
internal sealed class AptSourceSetup(IReadOnlyList<AptSource> sources, IProcessRunner observer, IProcessRunner privileged, string repositoryRoot)
{
    private const int MaxKeyBytes = 64 * 1024;
    private const string CodenameField = "VERSION_CODENAME=";

    /// <summary>
    /// Lists the repositories whose files differ in content, owner, or mode. The index refresh is the last step; it is
    /// pending after a change and when apt has no index of a repository.
    /// </summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        var codename = sources.Any(static source => source.NeedsCodename)
            ? await ReadCodename(cancellationToken).ConfigureAwait(false)
            : Result.Ok(string.Empty);
        List<SetupStep> steps = [];
        List<string> problems = [];
        var refresh = false;
        foreach (var source in sources)
        {
            if (source.NeedsCodename && codename.IsFailure)
            {
                problems.Add($"{source.Name}: {codename.ErrorDetails!.Detail}");
                continue;
            }

            var release = codename.IsSuccess ? codename.Value : string.Empty;
            var files = await Files(source, release, cancellationToken).ConfigureAwait(false);
            if (files.IsFailure)
            {
                problems.Add($"{source.Name}: {files.ErrorDetails!.Detail}");
                continue;
            }

            var installed = await AreInstalled(files.Value, cancellationToken).ConfigureAwait(false);
            if (!installed)
            {
                steps.Add(new SetupStep(
                    $"configure the apt repository {source.Name}{await Replacements(files.Value, cancellationToken).ConfigureAwait(false)}",
                    PackageChangePrivilege.Elevated,
                    async token => await Configure(files.Value, source.IndexPaths(release), token).ConfigureAwait(false)));
            }

            refresh |= !installed || !await HasIndex(source.IndexPaths(release), cancellationToken).ConfigureAwait(false);
        }

        if (refresh)
        {
            steps.Add(new SetupStep("refresh the apt package index", PackageChangePrivilege.Elevated, Refresh));
        }

        return new SetupObservation(steps, problems);
    }

    private async Task<Result<string>> ReadCodename(CancellationToken cancellationToken)
    {
        var release = await AptBootstrap.Command(observer, "cat", ["--", "/etc/os-release"], cancellationToken).ConfigureAwait(false);
        var codename = release.IsFailure
            ? null
            : release.Value.Split('\n').FirstOrDefault(static line => line.StartsWith(CodenameField, StringComparison.Ordinal))?[CodenameField.Length..].Trim('"');
        return !string.IsNullOrEmpty(codename) && codename.All(char.IsAsciiLetterLower)
            ? Result.Ok(codename)
            : Result.Error<string>("/etc/os-release names no release codename.");
    }

    private async Task<Result<SystemFile[]>> Files(AptSource source, string codename, CancellationToken cancellationToken)
    {
        try
        {
            var key = await BoundedReader.ReadFile(RepositoryPath.Parse(source.KeyFile).ResolveUnder(repositoryRoot), MaxKeyBytes, cancellationToken).ConfigureAwait(false);
            var file = key is null ? null : new SystemFile(source.KeyPath, key);
            return file switch
            {
                null => Result.Error<SystemFile[]>($"the key file {source.KeyFile} is larger than 64 KiB."),
                _ when !file.HasDigest(source.KeySha256) => Result.Error<SystemFile[]>($"the key file {source.KeyFile} does not match keySha256."),
                _ => Result.Ok<SystemFile[]>([file, new SystemFile(source.ListPath, Encoding.ASCII.GetBytes(source.SourceLine(codename)))]),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Result.Error<SystemFile[]>($"the key file {source.KeyFile} cannot be read: {exception.Message}");
        }
    }

    private async Task<bool> AreInstalled(SystemFile[] files, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            if (!await file.IsInstalled(observer, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<string> Replacements(SystemFile[] files, CancellationToken cancellationToken)
    {
        List<string> replaced = [];
        foreach (var file in files)
        {
            if (await file.ReplacesOther(observer, cancellationToken).ConfigureAwait(false))
            {
                replaced.Add(file.Path);
            }
        }

        return replaced.Count == 0 ? string.Empty : $" and replace {string.Join(" and ", replaced)}";
    }

    private async Task<bool> HasIndex(string[] paths, CancellationToken cancellationToken)
    {
        foreach (var path in paths)
        {
            var status = await AptBootstrap.Command(observer, "stat", ["--format=%f", "--", path], cancellationToken).ConfigureAwait(false);
            if (status.IsSuccess)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<Result> Configure(SystemFile[] files, string[] index, CancellationToken cancellationToken)
    {
        // WHY: Without the old index, a refresh that fails after this change stays pending in the next run.
        var removed = await AptBootstrap.Command(privileged, "rm", ["--force", "--", .. index], cancellationToken).ConfigureAwait(false);
        return removed.IsFailure
            ? removed.ToResult()
            : await SystemFile.Install(privileged, files, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> Refresh(CancellationToken cancellationToken)
    {
        var update = await AptBootstrap.Command(privileged, "apt-get", ["--error-on=any", "update"], cancellationToken).ConfigureAwait(false);
        return update.ToResult();
    }
}
