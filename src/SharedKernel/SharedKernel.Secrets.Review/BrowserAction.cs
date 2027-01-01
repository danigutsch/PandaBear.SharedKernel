namespace SharedKernel.Secrets.Review;

/// <summary>The requested action after the file browser releases the terminal.</summary>
internal enum BrowserAction
{
    /// <summary>Close the browser.</summary>
    Close,

    /// <summary>Review the selected document in a separate terminal session.</summary>
    EditFile,

    /// <summary>Refresh the file list and select the moved document.</summary>
    Moved,

    /// <summary>Open the repository's existing creation rules.</summary>
    EditRules,
}
