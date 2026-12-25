using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Adds the declared system Flatpak remotes and reads them back. It never changes a remote that exists.</summary>
/// <param name="remotes">The declared remotes.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="privileged">Runs programs through <c>sudo</c>.</param>
/// <param name="createClient">Creates the client of one download.</param>
internal sealed class FlatpakRemoteSetup(
    IReadOnlyList<FlatpakRemote> remotes, IProcessRunner observer, IProcessRunner privileged, Func<HttpClient> createClient)
{
    private const string Flatpak = "flatpak";
    private const int MaxDescriptionBytes = 1024 * 1024;

    /// <summary>Lists the remotes that do not exist, and reports a remote that is not as declared.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (remotes.Count == 0)
        {
            return SetupObservation.Nothing;
        }

        if (!await SystemProgram.Exists(observer, Flatpak, cancellationToken).ConfigureAwait(false))
        {
            return new SetupObservation([.. remotes.Select(Step)], []);
        }

        var existing = await List(cancellationToken).ConfigureAwait(false);
        return existing.IsFailure
            ? SetupObservation.Unknown(existing.ErrorDetails.Detail)
            : new SetupObservation(
                [.. remotes.Where(remote => !existing.Value.Contains(remote.Name)).Select(Step)],
                [.. remotes.Select(remote => Conflict(remote, existing.Value[remote.Name])).OfType<string>()]);
    }

    private static string? Conflict(FlatpakRemote remote, IEnumerable<string[]> rows) => rows.Select(columns => Conflict(remote, columns)).OfType<string>().FirstOrDefault();

    private static string? Conflict(FlatpakRemote remote, string[] columns)
    {
        if (columns is not [_, var url, ..])
        {
            return $"flatpak printed no address for the system remote {remote.Name}.";
        }

        string[] options = columns.Length > 2 ? columns[2].Split(',') : [];
        var state = remote.HasRepository(url) ? null : "with another address";
        state ??= options.Contains("no-gpg-verify", StringComparer.Ordinal) ? "without signature verification" : null;
        state ??= options.Contains("disabled", StringComparer.Ordinal) ? "and is disabled" : null;
        return state is null ? null : $"the system remote {remote.Name} exists {state}; it is not changed.";
    }

    private async Task<Result<ILookup<string, string[]>>> List(CancellationToken cancellationToken)
    {
        var listed = await AptBootstrap.Command(
            observer, Flatpak, ["remotes", "--system", "--show-disabled", "--columns=name,url,options"], cancellationToken).ConfigureAwait(false);
        return listed.IsFailure
            ? Result.Error<ILookup<string, string[]>>(listed.ErrorDetails.Detail)
            : Result.Ok(listed.Value.Split('\n').Select(static line => line.Split('\t')).ToLookup(static columns => columns[0], StringComparer.Ordinal));
    }

    private SetupStep Step(FlatpakRemote remote) => new(
        $"add the Flatpak remote {remote.Name} from {remote.Url}",
        PackageChangePrivilege.Elevated,
        async token =>
        {
            if (!await SystemProgram.Exists(observer, Flatpak, token).ConfigureAwait(false))
            {
                return Result.Unavailable("/usr/bin/flatpak is not installed.");
            }

            var added = remote.Sha256 is { } sha256
                ? await AddPinned(remote, sha256, token).ConfigureAwait(false)
                : await Add(remote, remote.Url, token).ConfigureAwait(false);
            return added.IsFailure ? added : await Verify(remote, token).ConfigureAwait(false);
        });

    private async Task<Result> AddPinned(FlatpakRemote remote, string sha256, CancellationToken cancellationToken)
    {
        var description = await PinnedAsset.Fetch(createClient, remote.Url, sha256, MaxDescriptionBytes, cancellationToken).ConfigureAwait(false);
        if (description.IsFailure)
        {
            return description.ToResult();
        }

        var name = remote.Name + ".flatpakrepo";
        return await VerifiedCopies.Use(
            privileged,
            [(name, description.Value)],
            async (directory, token) => await Add(remote, $"{directory}/{name}", token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds the remote. Without <c>--if-not-exists</c>, with which flatpak resets the filter of a remote that exists.</summary>
    private async Task<Result> Add(FlatpakRemote remote, string location, CancellationToken cancellationToken)
    {
        var added = await AptBootstrap.Command(
            privileged, Flatpak, ["remote-add", "--system", "--", remote.Name, location], cancellationToken).ConfigureAwait(false);
        return added.ToResult();
    }

    /// <summary>
    /// Reads the added remote back. flatpak adds a remote without signature verification when its description holds no key, and the
    /// description decides the repository address.
    /// </summary>
    private async Task<Result> Verify(FlatpakRemote remote, CancellationToken cancellationToken)
    {
        var listed = await List(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed.ToResult();
        }

        var problem = listed.Value.Contains(remote.Name)
            ? Conflict(remote, listed.Value[remote.Name])
            : $"the system remote {remote.Name} is not listed after flatpak added it.";
        return problem is null ? Result.Ok() : Result.Error(problem);
    }
}
