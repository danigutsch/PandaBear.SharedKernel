namespace SharedKernel.Secrets;

/// <summary>The document formats whose SOPS metadata this library reads.</summary>
public enum SopsFormat
{
    /// <summary>YAML, read with the shared configuration YAML reader and limited to the subset that SOPS writes.</summary>
    Yaml,

    /// <summary>JSON.</summary>
    Json,
}
