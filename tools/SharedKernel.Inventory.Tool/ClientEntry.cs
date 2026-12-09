namespace SharedKernel.Inventory.Tool;

/// <summary>One service of the client catalog: where it runs, who must reach it, the apps that open it and the reasons no app exists.</summary>
/// <param name="Service">The portal-catalog host, or the name of a planned service.</param>
/// <param name="Label">The first column of the table.</param>
/// <param name="Reach"><c>family</c> or <c>operator</c>; it decides which platforms must be answered.</param>
/// <param name="Host">The key of the machine that serves it.</param>
/// <param name="Planned">Whether the service is under decision and not yet published.</param>
/// <param name="App">The name of its deployment, or <see langword="null"/>.</param>
/// <param name="Clients">The apps in preference order.</param>
/// <param name="Gaps">The reason per platform that has no app, with white space collapsed.</param>
internal sealed record ClientEntry(string Service, string Label, string Reach, string Host, bool Planned, string? App, IReadOnlyList<ClientApp> Clients, IReadOnlyDictionary<string, string> Gaps)
{
    /// <summary>The platforms that at least one app covers.</summary>
    internal IReadOnlySet<string> Covered => Clients.SelectMany(static client => client.Installs.Keys).ToHashSet(StringComparer.Ordinal);
}
