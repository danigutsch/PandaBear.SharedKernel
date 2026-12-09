namespace SharedKernel.InfrastructureInventory;

/// <summary>Site policy for the application's credentials, polling consumer and optical character recognition.</summary>
/// <param name="Owner">Local break-glass account used for the initial installation.</param>
/// <param name="SigningKey">Django secret key reference.</param>
/// <param name="DatabasePassword">Dedicated PostgreSQL role password.</param>
/// <param name="OidcProviders">Optional encrypted native allauth provider configuration.</param>
/// <param name="OcrLanguages">Ordered Tesseract recognition languages.</param>
/// <param name="Consumer">Polling, stability and concurrent OCR worker bounds.</param>
public sealed record PaperlessSettings(PaperlessOwner Owner, ServicePassword SigningKey, ServicePassword DatabasePassword, ServicePassword? OidcProviders,
    IReadOnlyList<string> OcrLanguages, PaperlessConsumer Consumer);
