namespace SharedKernel.Workstation;

/// <summary>A file of the repository that takes the place of a variable in the cloud-init data.</summary>
/// <param name="Variable">The name of the variable.</param>
/// <param name="Source">The file, as a path below the root.</param>
/// <param name="Sha256">The SHA-256 that the file must have.</param>
/// <param name="Indent">The number of spaces before each line, for a block of YAML.</param>
/// <param name="IsTemplate">Whether the variables that every guest has are replaced in the file too.</param>
internal sealed record GuestInclude(string Variable, string Source, string Sha256, int Indent = 0, bool IsTemplate = false)
{
    /// <summary>Gets why the entry is invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (TemplateText.IsVariable(Variable) && !GuestVariables.Names.Contains(Variable, StringComparer.Ordinal),
            $"variable must be a name of ASCII letters, digits, and underscores that starts with a letter, and none of {string.Join(", ", GuestVariables.Names)}."),
        (DeclarationRules.IsRelativePath(Source), "source must be a path below the root with / separators."),
        (GuestForm.IsDigest(Sha256), "sha256 must be 64 lowercase hexadecimal digits."),
        (Indent is >= 0 and <= 64, "indent must be between 0 and 64."));
}
