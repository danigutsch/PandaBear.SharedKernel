namespace SharedKernel.Workstation;

/// <summary>Where the disks of the guest are.</summary>
/// <param name="RootSize">The size of the disk of the system, such as <c>40GiB</c>.</param>
/// <param name="PersistentMount">The directory in the guest whose content stays when the guest is created again.</param>
/// <param name="Volume">The encrypted volume that is created for the guest, or <see langword="null"/>.</param>
/// <param name="Source">The block device below <c>/dev</c> that is used in its place, or <see langword="null"/>.</param>
internal sealed record GuestStorageSettings(string RootSize, string PersistentMount, GuestVolumeSettings? Volume = null, string? Source = null)
{
    /// <summary>The directories below <c>/dev</c> in which accounts can create entries, or that show what a process has open.</summary>
    private static readonly string[] Shared = ["shm", "mqueue", "fd", "pts", "hugepages"];

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (GuestForm.IsSize(RootSize), "rootSize must be a whole number of gibibytes, such as 40GiB."),
        (GuestForm.IsPath(PersistentMount), "persistentMount must be an absolute path of plain names."),
        (Volume is null != Source is null, "volume and source are two ways to say where the disks are, so exactly one of them must be there."),
        (Source is null || (GuestForm.IsPath(Source) && Source.Split('/') is ["", "dev", var first, ..] && !Shared.Contains(first, StringComparer.Ordinal)),
            $"source must be a block device below /dev, and not in {string.Join(", ", Shared.Select(static name => "/dev/" + name))}."))
        ?? GuestForm.Within("volume", Volume?.Problem);

    /// <summary>Gets the block device that holds the disks.</summary>
    public string Device => Volume?.Device ?? Source!;
}
