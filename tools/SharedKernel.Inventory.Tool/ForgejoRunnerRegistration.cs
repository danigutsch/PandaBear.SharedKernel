namespace SharedKernel.Inventory.Tool;

/// <summary>One declared Actions runner registration: whose it is, what it is called, which labels it must offer and which repositories must see it.</summary>
/// <param name="Owner">The organization or user that the registration belongs to. A registration grants exactly one owner's repositories.</param>
/// <param name="Name">The name of the runner row at the forge.</param>
/// <param name="IsUser">Whether <paramref name="Owner"/> is a user rather than an organization.</param>
/// <param name="Labels">The exact set of labels the runner must offer; empty when the registration is only minted.</param>
/// <param name="Serves">The <c>owner/name</c> repositories whose jobs this runner must be able to claim.</param>
internal sealed record ForgejoRunnerRegistration(string Owner, string Name, bool IsUser, IReadOnlyList<string> Labels, IReadOnlyList<string> Serves)
{
    /// <summary>Gets the API path of the registrations of this owner.</summary>
    internal string Scope => IsUser ? "user/actions/runners" : $"orgs/{Uri.EscapeDataString(Owner)}/actions/runners";

    /// <summary>Gets a short label for output.</summary>
    internal string Display => $"{Owner}/{Name}";
}
