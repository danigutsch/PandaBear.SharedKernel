using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Finds the programs of SSH at their fixed place, so <c>PATH</c> cannot choose what gets the key or the token.</summary>
/// <param name="programs">Knows which programs the host has.</param>
internal sealed class GuestProgramResolver(GuestPrograms programs) : IExecutableResolver
{
    /// <inheritdoc />
    public string? Find(string command) => $"/usr/bin/{command}" is var path && programs.Exists(path) ? path : null;
}
