namespace SharedKernel.Secrets;

/// <summary>The encrypted file formats the repository browser lists.</summary>
public enum SecretFileKind
{
    /// <summary>A SOPS YAML or JSON document.</summary>
    Sops,

    /// <summary>A standalone age envelope.</summary>
    Age,
}
