namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Identifies the YAML node shapes accepted as the value of a native merge key.</summary>
internal enum MergeShape
{
    /// <summary>A scalar or a sequence containing values other than mappings.</summary>
    Other,

    /// <summary>A mapping, possibly reached through an alias.</summary>
    Mapping,

    /// <summary>A sequence in which every item is a mapping.</summary>
    MappingSequence
}
