namespace SharedKernel.Workstation;

/// <summary>A JSON file of the repository with a list of domains that the guest can reach.</summary>
/// <param name="File">The file, as a path below the root.</param>
/// <param name="Member">The property of the top object that holds the list.</param>
internal sealed record GuestDomainFile(string File, string Member)
{
    /// <summary>Gets why the entry is invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (DeclarationRules.IsRelativePath(File), "file must be a path below the root with / separators."),
        (DeclarationRules.IsText(Member), "member must be the name of a property."));
}
