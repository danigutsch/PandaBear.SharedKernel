namespace SharedKernel.Testing;

/// <summary>
/// Turns a missing host capability into a failure instead of a skip when the test run requires it. A capability probe, such as
/// <see cref="FileSystemProbes.CanCreateSymbolicLinks"/>, passes its answer through <see cref="Require"/>, so a run that lists the
/// capability in <see cref="RequiredVariable"/>, as a CI job that provides it does, fails loudly where the host lacks it.
/// </summary>
/// <remarks>
/// The operating system is not a capability: a probe such as <see cref="PlatformProbes.IsLinux"/> keeps skipping, because a run may
/// legitimately use another operating system. A capability that names a program is named after the program, such as <c>age</c>.
/// </remarks>
public static class HostCapabilities
{
    /// <summary>
    /// The environment variable that lists the capabilities the run requires, separated by commas, such as
    /// <c>unix-tools,symbolic-links,access-denial,shared-memory</c>. Names match without regard to case.
    /// </summary>
    public const string RequiredVariable = "REQUIRE_HOST_CAPABILITIES";

    /// <summary>Gets a value indicating whether <see cref="RequiredVariable"/> lists <paramref name="capability"/>.</summary>
    /// <param name="capability">The name of the capability, such as <see cref="FileSystemProbes.SymbolicLinksCapability"/>.</param>
    /// <returns><see langword="true"/> when the run requires the capability.</returns>
    /// <exception cref="ArgumentException"><paramref name="capability"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="capability"/> is <see langword="null"/>.</exception>
    public static bool IsRequired(string capability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        var required = Environment.GetEnvironmentVariable(RequiredVariable);
        if (string.IsNullOrWhiteSpace(required))
        {
            return false;
        }

        foreach (var name in required.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(name, capability, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether the host has a capability, for a <c>SkipUnless</c> condition, and throws instead of returning
    /// <see langword="false"/> when the run requires the capability.
    /// </summary>
    /// <param name="capability">The name of the capability, such as <see cref="FileSystemProbes.SymbolicLinksCapability"/>.</param>
    /// <param name="available">Whether the probe found the capability.</param>
    /// <param name="unavailableReason">The skip reason of the probe, which the failure repeats.</param>
    /// <returns><paramref name="available"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="capability"/> or <paramref name="unavailableReason"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="capability"/> or <paramref name="unavailableReason"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The capability is missing and <see cref="RequiredVariable"/> lists it.</exception>
    public static bool Require(string capability, bool available, string unavailableReason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        ArgumentException.ThrowIfNullOrWhiteSpace(unavailableReason);
        if (available || !IsRequired(capability))
        {
            return available;
        }

        throw new InvalidOperationException(
            $"{unavailableReason} {RequiredVariable} lists '{capability}', so the test fails instead of skipping.");
    }
}
