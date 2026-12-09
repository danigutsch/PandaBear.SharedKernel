namespace SharedKernel.Inventory.Tool;

/// <summary>An object that deliberately lives only in the database, with the reason that it has no declaration.</summary>
/// <param name="Kind">The name of the kind.</param>
/// <param name="Identity">The identity that the audit prints for the object.</param>
/// <param name="Reason">Why the object is allowed to exist undeclared. A ledger without reasons cannot hide objects.</param>
internal sealed record AuthentikLiveOnly(string Kind, string Identity, string Reason);
