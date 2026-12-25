namespace SharedKernel.Packages;

/// <summary>The declared release assets in <c>.config/sharedkernel-externals.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Archives">Optional. The archives that are installed as directory trees.</param>
/// <param name="Executables">Optional. The assets that are installed as one executable file.</param>
internal sealed record ExternalsConfigurationDocument(
    int Version,
    ExternalArchiveDocument?[]? Archives = null,
    ExternalExecutableDocument?[]? Executables = null);
