namespace SharedKernel.Inventory.Tool;

/// <summary>The kind of Forgejo account a command signs in with, which fixes both the declared credential and the privilege check.</summary>
internal enum ForgejoRole
{
    /// <summary>The declared operator, who must be a site administrator because the command uses <c>/admin/*</c> routes or needs a complete listing.</summary>
    SiteAdmin,

    /// <summary>The declared delegate, who must not be a site administrator because repository or organization owner rights are enough.</summary>
    Owner
}
