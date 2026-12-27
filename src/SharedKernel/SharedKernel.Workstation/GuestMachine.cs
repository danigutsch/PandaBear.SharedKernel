namespace SharedKernel.Workstation;

/// <summary>The guest as its provider holds it.</summary>
/// <param name="State">Whether it is complete and runs.</param>
/// <param name="Address">The address that its network device may use, or an empty text.</param>
/// <param name="Problem">How it differs from a new guest in what isolates it, or <see langword="null"/>.</param>
internal sealed record GuestMachine(GuestState State, string Address, string? Problem = null);
