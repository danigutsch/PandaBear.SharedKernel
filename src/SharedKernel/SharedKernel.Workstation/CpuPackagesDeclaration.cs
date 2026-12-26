namespace SharedKernel.Workstation;

/// <summary>The microcode package that a physical host needs for its processor.</summary>
/// <param name="vendors">
/// The packages by the <c>vendor_id</c> of <c>/proc/cpuinfo</c>, such as <c>GenuineIntel</c>. At least one. A package is <c>intel-microcode</c>
/// or <c>amd64-microcode</c>.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="vendors"/> is <see langword="null"/>.</exception>
public sealed class CpuPackagesDeclaration(IReadOnlyDictionary<string, string> vendors)
{
    /// <summary>Gets the packages by the vendor of the processor.</summary>
    public IReadOnlyDictionary<string, string> Vendors { get; } = vendors ?? throw new ArgumentNullException(nameof(vendors));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (Vendors.Count == 0)
            {
                return "vendors must have at least one vendor.";
            }

            if (Vendors.Keys.Any(static vendor => !DeclarationRules.IsName(vendor, string.Empty)))
            {
                return "vendors must have names of ASCII letters and digits, such as GenuineIntel.";
            }

            // WHY: Root installs the package, and its scripts run as root, so no other package can be named.
            var wrong = Vendors.FirstOrDefault(static vendor => vendor.Value is not ("intel-microcode" or "amd64-microcode")).Key;
            return wrong is null ? null : $"vendors.{wrong} must be intel-microcode or amd64-microcode.";
        }
    }
}
