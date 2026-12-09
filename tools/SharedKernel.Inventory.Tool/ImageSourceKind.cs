namespace SharedKernel.Inventory.Tool;

/// <summary>The place a site writes image references down.</summary>
internal enum ImageSourceKind
{
    /// <summary>The <c>image</c> of each service in one Compose file.</summary>
    Compose,

    /// <summary>The <c>image</c> of each service in every Compose file under a directory.</summary>
    ComposeTree,

    /// <summary>Every mapping that holds a <c>repository</c> and a <c>tag</c>.</summary>
    Catalog,

    /// <summary>The top-level variables of a YAML file whose names start with a prefix and end with <c>image</c>.</summary>
    Variables,

    /// <summary>The image of each <c>FROM</c> line of a Containerfile.</summary>
    Containerfile
}
