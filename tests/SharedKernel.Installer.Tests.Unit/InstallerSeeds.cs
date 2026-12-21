namespace SharedKernel.Installer.Tests.Unit;

/// <summary>Names the synthetic site templates, key and commissioning state that the installer seed tests start from.</summary>
internal static class InstallerSeeds
{
    /// <summary>A synthetic Ed25519 public key in OpenSSH text form.</summary>
    public const string Key = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g";

    /// <summary>A site template that names every placeholder the Ubuntu seed fills.</summary>
    public const string UbuntuTemplate = "serial: __DISK_SERIAL__\nhostname: __HOSTNAME__\nusername: __USERNAME__\npassword: __PASSWORD_HASH__\nkey: __TEMPORARY_UNLOCK__\nauthorized-keys:\n  - __SSH_PUBLIC_KEY__\n";

    /// <summary>A site template that names every placeholder the Debian preseed fills.</summary>
    public const string DebianTemplate = "__STORAGE__\nd-i passwd/username string __ACCOUNT__\nd-i passwd/user-fullname string __FULL_NAME__\nd-i preseed/late_command string KEY=__PUBLIC_KEY__ sh /cdrom/bootstrap\n";

    /// <summary>Creates a host that declares disk <c>disk</c> and carries <paramref name="key"/>.</summary>
    /// <param name="key">The public key the host trusts.</param>
    /// <returns>The host.</returns>
    public static UbuntuHost HostWithKey(string key = Key) => new("disk", "host", "guest", key);

    /// <summary>Creates a commissioning that confirms disk <c>disk</c>, the disk <see cref="HostWithKey"/> declares.</summary>
    /// <returns>The commissioning.</returns>
    public static UbuntuCommissioning ConfirmedDisk() => new("disk", "unlock", "hash");
}
