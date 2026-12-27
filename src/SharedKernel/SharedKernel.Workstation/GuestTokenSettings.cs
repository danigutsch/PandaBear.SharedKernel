using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>The short-lived token that the host delivers into the guest.</summary>
/// <param name="Repositories">The names of the repositories that the token is for, without their owner.</param>
/// <param name="Permissions">The permissions of the token, such as <c>contents</c> with <c>write</c>.</param>
/// <param name="GuestFile">The file in the guest that gets the token. Its directory belongs to the account that the host logs in to.</param>
internal sealed partial record GuestTokenSettings(IReadOnlyList<string> Repositories, IReadOnlyDictionary<string, string> Permissions, string GuestFile)
{
    private const int MaxRepositories = 500;

    /// <summary>The permissions that a guest can need for the work on a repository. No other one reaches the settings, the secrets, or an organization.</summary>
    private static readonly string[] PermissionNames = ["contents", "pull_requests", "issues", "metadata", "statuses", "checks", "actions"];

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    /// <remarks>An empty list of repositories would mean every repository of the installation.</remarks>
    public string? Problem => GuestForm.First(
        (Repositories.Count is >= 1 and <= MaxRepositories, "repositories must name between 1 and 500 repositories."),
        (Permissions.Count > 0, "permissions must name at least one permission."),
        (Permissions.All(static permission => PermissionNames.Contains(permission.Key, StringComparer.Ordinal) && permission.Value is "read" or "write"),
            $"permissions must be names out of {string.Join(", ", PermissionNames)}, each with read or write."),
        (GuestForm.IsPath(GuestFile), "guestFile must be an absolute path of plain names."))
        ?? DeclarationRules.Entries(Repositories, "repositories", "the name of a repository without its owner", static name => Repository.IsMatch(name));

    [GeneratedRegex(@"\A[A-Za-z0-9_][A-Za-z0-9._-]{0,99}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Repository { get; }
}
