namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Identifies the syntax of a configuration value without assigning application types.</summary>
public enum YamlValueKind
{
    /// <summary>A text value.</summary>
    Scalar,

    /// <summary>A reference to an anchor whose interpretation belongs to the consumer.</summary>
    Alias,

    /// <summary>An ordered collection of values.</summary>
    Sequence,

    /// <summary>An ordered collection of key and value pairs.</summary>
    Mapping
}
