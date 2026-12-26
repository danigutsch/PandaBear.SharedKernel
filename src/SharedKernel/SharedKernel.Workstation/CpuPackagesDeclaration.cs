using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>The apt package that a physical host needs for its processor, such as the microcode.</summary>
/// <param name="vendors">The packages by the <c>vendor_id</c> of <c>/proc/cpuinfo</c>, such as <c>GenuineIntel</c>. At least one.</param>
/// <exception cref="ArgumentNullException"><paramref name="vendors"/> is <see langword="null"/>.</exception>
public sealed partial class CpuPackagesDeclaration(IReadOnlyDictionary<string, string> vendors)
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

            // WHY: JSON can hold null values in spite of the type.
            var wrong = Vendors.FirstOrDefault(static vendor => !PackageName().IsMatch(vendor.Value ?? string.Empty)).Key;
            return wrong is null ? null : $"vendors.{wrong} must be the name of an apt package of lowercase letters, digits, and - between them.";
        }
    }

    // WHY: apt-get reads a trailing - as a removal, a trailing + as an installation, /, =, and ^ as selectors, and a . as part of a pattern.
    [GeneratedRegex(@"\A[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PackageName();
}
