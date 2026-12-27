namespace SharedKernel.Workstation;

/// <summary>What the declared settings of an agent can take from the host.</summary>
/// <param name="Variables">The variables of the texts.</param>
/// <param name="PrivateFiles">The private files, the only ones that can then name a host, or <see langword="null"/> for any file of the account.</param>
/// <param name="Note">Receives what was left out.</param>
/// <param name="Removal">Receives what an installed list loses, which only the observation before the change can tell.</param>
internal sealed record SettingsHost(IReadOnlyDictionary<string, string> Variables, PrivateFilesDeclaration? PrivateFiles, Action<string> Note, Action<string> Removal);
