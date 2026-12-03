using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>Validates literal NuGet package identifiers for scaffolded package policy.</summary>
internal static partial class ScaffoldPackageId
{
    /// <summary>Checks the allowed length, characters and separators of an exact package ID.</summary>
    internal static bool IsValid(string id) => NuGetTrialProps.IsPackageId(id) && Pattern().IsMatch(id);

    [GeneratedRegex(@"\A[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
