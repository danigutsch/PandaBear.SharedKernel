using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Adds the declared system Flatpak remotes. It never changes a remote that exists.</summary>
/// <param name="remotes">The declared remotes.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="privileged">Runs programs through <c>sudo</c>.</param>
internal sealed class FlatpakRemoteSetup(IReadOnlyList<FlatpakRemote> remotes, IProcessRunner observer, IProcessRunner privileged)
{
    private const string Flatpak = "flatpak";

    /// <summary>Lists the remotes that do not exist, and reports a remote that has another address or is disabled.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (remotes.Count == 0)
        {
            return SetupObservation.Nothing;
        }

        if (!await SystemProgram.Exists(observer, Flatpak, cancellationToken).ConfigureAwait(false))
        {
            return new SetupObservation([.. remotes.Select(Add)], []);
        }

        var listed = await AptBootstrap.Command(
            observer, Flatpak, ["remotes", "--system", "--show-disabled", "--columns=name,url,options"], cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return SetupObservation.Unknown(listed.ErrorDetails!.Detail);
        }

        var existing = listed.Value.Split('\n').Select(static line => line.Split('\t')).ToLookup(static columns => columns[0], StringComparer.Ordinal);
        List<SetupStep> steps = [];
        List<string> problems = [];
        foreach (var remote in remotes)
        {
            if (!existing.Contains(remote.Name))
            {
                steps.Add(Add(remote));
            }
            else if (existing[remote.Name].Select(columns => Conflict(remote, columns)).OfType<string>().FirstOrDefault() is { } conflict)
            {
                problems.Add(conflict);
            }
        }

        return new SetupObservation(steps, problems);
    }

    private static string? Conflict(FlatpakRemote remote, string[] columns) => columns switch
    {
        [_, var url, ..] when !remote.HasRepository(url) => $"the system remote {remote.Name} exists with another address; it is not changed.",
        [_, _, var options, ..] when options.Split(',').Contains("disabled", StringComparer.Ordinal) => $"the system remote {remote.Name} exists and is disabled; it is not changed.",
        [_, _, ..] => null,
        _ => $"flatpak printed no address for the system remote {remote.Name}.",
    };

    private SetupStep Add(FlatpakRemote remote) => new(
        $"add the Flatpak remote {remote.Name} from {remote.Url}",
        PackageChangePrivilege.Elevated,
        async token =>
        {
            if (!await SystemProgram.Exists(observer, Flatpak, token).ConfigureAwait(false))
            {
                return Result.Unavailable("/usr/bin/flatpak is not installed.");
            }

            var added = await AptBootstrap.Command(
                privileged, Flatpak, ["remote-add", "--system", "--if-not-exists", remote.Name, remote.Url], token).ConfigureAwait(false);
            return added.ToResult();
        });
}
