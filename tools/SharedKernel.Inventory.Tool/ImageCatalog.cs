namespace SharedKernel.Inventory.Tool;

/// <summary>Where a site's catalog of apps lives and which of its keys hold what: the declaration supplies the layout, the code assumes none.</summary>
/// <param name="File">The repository-relative catalog file.</param>
/// <param name="List">The top-level key of the sequence of apps.</param>
/// <param name="Name">The key of an app that holds its name.</param>
/// <param name="Sections">The key of an app whose mapping values are searched for the selector.</param>
/// <param name="Selector">The key whose scalar holds the major as its first run of digits.</param>
/// <param name="StackSuffix">A suffix that a stack's directory name has and the app's name lacks, or <see langword="null"/>.</param>
internal sealed record ImageCatalog(string File, string List, string Name, string Sections, string Selector, string? StackSuffix);
