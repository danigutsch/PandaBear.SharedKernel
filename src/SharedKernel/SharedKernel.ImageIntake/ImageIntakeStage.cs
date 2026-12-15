namespace SharedKernel.ImageIntake;

/// <summary>A step of the intake whose duration the host can record.</summary>
public enum ImageIntakeStage
{
    /// <summary>Copying the upload into a bounded seekable lease.</summary>
    Spool,

    /// <summary>Scanning the raw bytes.</summary>
    Scan,

    /// <summary>Recognizing the format and removing metadata.</summary>
    Sanitize,

    /// <summary>Reading the stored size within the decode limits.</summary>
    Probe
}
