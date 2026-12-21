using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Judges a restored ntfy auth snapshot against the devices that the declaration says must still sign in.</summary>
internal static class NtfyRestoreChecker
{
    // ntfy stores bcrypt hashes. Length rather than prefix is the test: what matters is that a credential survived, and pinning the algorithm would fail a healthy database the day ntfy changes it.
    private const int MinimumHashLength = 20;

    /// <summary>Lists every reason that the restored database authenticates one of the declared devices nowhere.</summary>
    /// <param name="snapshot">What the restored database holds.</param>
    /// <param name="devices">The declared device user names.</param>
    /// <param name="topic">The topic that every device must be able to read.</param>
    public static List<string> Failures(NtfyAuthSnapshot snapshot, IReadOnlyList<string> devices, string topic)
    {
        var failures = new List<string>();
        foreach (var name in devices)
        {
            if (!snapshot.Users.TryGetValue(name, out var user))
            {
                failures.Add($"{name}: declared and absent from the restored database ({snapshot.Users.Count.ToString(CultureInfo.InvariantCulture)} user(s) restored) - that phone would 401 on the alert channel");
                continue;
            }

            if (user.Deleted)
            {
                failures.Add($"{name}: tombstoned (user.deleted is set) - restored as a deleted account, which authenticates nobody");
            }

            if (user.HashLength < MinimumHashLength)
            {
                failures.Add($"{name}: password hash did not survive ({user.HashLength.ToString(CultureInfo.InvariantCulture)} chars) - the row is there and the login is not");
            }

            // WHY: An admin reads every topic by role, so a missing grant row is correct for one; a device user is deny-all until user_access says otherwise.
            if (user.Role != "admin" && !snapshot.Grants.Contains((user.Id, topic)))
            {
                failures.Add($"{name}: no read grant on topic {topic} - ntfy runs deny-all, so a row without the grant is silence");
            }
        }

        return failures;
    }
}
