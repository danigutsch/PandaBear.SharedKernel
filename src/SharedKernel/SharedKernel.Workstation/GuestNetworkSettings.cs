namespace SharedKernel.Workstation;

/// <summary>The bridge between the host and the guest.</summary>
/// <param name="Bridge">The name of the interface.</param>
/// <param name="Address">The address of the host on a new bridge, such as <c>172.30.5.1/24</c>, or <see langword="null"/> when the provider chooses one.</param>
/// <param name="GuestHostNumber">The last number of the address of the guest.</param>
internal sealed record GuestNetworkSettings(string Bridge, string? Address = null, int GuestHostNumber = 10)
{
    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (GuestForm.IsIdentifier(Bridge) && Bridge.Length <= GuestForm.MaxInterface, "bridge must be at most 15 lowercase letters, digits, and hyphens, and start with a letter."),
        (GuestHostNumber is >= 1 and <= 254, "guestHostNumber must be between 1 and 254."),
        (Address is null || GuestNetwork.IsDeclarable(Address, GuestHostNumber),
            "address must be a host address with /24 in 10.0.0.0/8, 172.16.0.0/12, or 192.168.0.0/16, such as 172.30.5.1/24, whose last number is not 0, 255, or guestHostNumber."));
}
