namespace SharedKernel.Workstation;

/// <summary>A logical volume that is created for the guest and encrypted with LUKS.</summary>
/// <param name="VolumeGroup">The volume group, which exists.</param>
/// <param name="LogicalVolume">The name of the logical volume.</param>
/// <param name="Size">The size, such as <c>100GiB</c>.</param>
/// <param name="Mapper">The name of the unlocked device below <c>/dev/mapper</c>.</param>
/// <param name="KeyFile">The file below a directory of <c>/etc</c> with the key, which only root can read.</param>
internal sealed record GuestVolumeSettings(string VolumeGroup, string LogicalVolume, string Size, string Mapper, string KeyFile)
{
    private const string Name = "must be at most 31 lowercase letters, digits, and hyphens, and start with a letter.";

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (GuestForm.IsIdentifier(VolumeGroup), "volumeGroup " + Name),
        (GuestForm.IsIdentifier(LogicalVolume), "logicalVolume " + Name),
        (GuestForm.IsSize(Size), "size must be a whole number of gibibytes, such as 100GiB."),
        (GuestForm.IsIdentifier(Mapper), "mapper " + Name),
        (GuestForm.IsPath(KeyFile) && KeyFile.StartsWith("/etc/", StringComparison.Ordinal) && KeyFile.Count(static character => character == '/') > 2,
            "keyFile must be a file in a directory below /etc."),
        (!KeyFile.StartsWith("/etc/", StringComparison.Ordinal) || !SystemFileEntry.IsGuarded(KeyFile["/etc/".Length..]),
            "keyFile must not be in a place that can give root access or belongs to another command."));

    /// <summary>Gets the volume as LVM names it.</summary>
    public string Volume => $"{VolumeGroup}/{LogicalVolume}";

    /// <summary>Gets the unlocked device.</summary>
    public string Device => "/dev/mapper/" + Mapper;
}
