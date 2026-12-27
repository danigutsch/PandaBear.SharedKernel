namespace SharedKernel.Forge;

/// <summary>Identifies a forge: the service that hosts repositories, pull requests, and CI runs.</summary>
public enum ForgeKind
{
    /// <summary>GitHub, at <c>https://github.com</c>.</summary>
    GitHub,

    /// <summary>A Forgejo instance, at its own address.</summary>
    Forgejo
}
