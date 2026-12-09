namespace SharedKernel.Inventory.Tool;

/// <summary>How a registry reference condition judges a registry entry.</summary>
internal enum SecretsDocConditionKind
{
    /// <summary>The field is present and is not empty, false or zero.</summary>
    Truthy,

    /// <summary>The field is anything but an explicit <c>false</c>, so a missing field holds.</summary>
    NotFalse,

    /// <summary>Every child holds.</summary>
    All,

    /// <summary>At least one child holds.</summary>
    Any,

    /// <summary>The one child does not hold.</summary>
    Not
}
