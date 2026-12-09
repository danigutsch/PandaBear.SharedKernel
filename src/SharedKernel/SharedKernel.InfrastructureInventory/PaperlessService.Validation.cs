using System.Net.Mail;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

public sealed partial record PaperlessService
{
    /// <summary>Validates an archive before materializing any native resources.</summary>
    internal void Validate(Inventory site, HashSet<string> ids, string field, ValidationErrors errors)
    {
        var library = Library;
        if (!ids.Add(Id + "-db") || !ids.Add(Id + "-broker") || !ids.Add(Id + "-db-user"))
        {
            errors.Add(field + ".id", "The archive requires distinct database, broker and database role resource names.");
        }

        if (!ServiceValidation.PublicHttpUrl(ExternalUrl) || ExternalUrl.AbsolutePath != "/" || (ExternalUrl.Scheme != "https" && !ExternalUrl.IsLoopback))
        {
            errors.Add(field + ".externalUrl", "Supply the public HTTPS origin or a loopback test origin.");
        }

        var colocated = site.Services.Where(other => other.Host == Host).ToArray();
        if (!ServiceValidation.AbsoluteDirectory(library.Root) || colocated.Any(other => ServiceValidation.Overlaps(other.StorageRoot, library.Root))
            || colocated.OfType<PaperlessService>().Any(other => other.Id != Id && ServiceValidation.Overlaps(other.Library.Root, library.Root)))
        {
            errors.Add(field + ".libraryRoot", "Use a dedicated library outside all local service state and other libraries.");
        }

        if (!Digest(library.MarkerSha256) || !Digest(library.Readback.OriginalSha256) || library.Readback.OriginalBytes < 1 || library.Readback.DocumentId < 1)
        {
            errors.Add(field + ".readback", "Supply the library marker SHA-256 and the original document ID, positive byte count and SHA-256.");
        }

        ValidateSettings(Settings, field, errors);
        ValidateCredentials(this, site.Secrets, ids, field, errors);
    }

    private static void ValidateSettings(PaperlessSettings settings, string field, ValidationErrors errors)
    {
        var owner = settings.Owner;
        if (!ServiceValidation.Name(owner.Username) || !MailAddress.TryCreate(owner.Email, out var address) || address.Address != owner.Email)
        {
            errors.Add(field + ".owner", "Supply a local operator name and email address.");
        }

        var languages = settings.OcrLanguages;
        if (languages.Count is < 1 or > 16 || languages.Distinct(StringComparer.Ordinal).Count() != languages.Count
            || languages.Any(language => language.Length != 3 || !language.All(char.IsAsciiLetterLower)))
        {
            errors.Add(field + ".ocrLanguages", "Supply a distinct ordered set of three-letter Tesseract recognition languages.");
        }

        var consumer = settings.Consumer;
        if (consumer.PollingSeconds is < 1 or > 3600 || consumer.StabilitySeconds is < 1 or > 3600 || consumer.Workers is < 1 or > 64 || consumer.ThreadsPerWorker is < 1 or > 64)
        {
            errors.Add(field + ".consumer", "Supply polling and stability intervals from one second to one hour, and worker and thread counts from one to sixty-four.");
        }
    }

    private static void ValidateCredentials(PaperlessService service, IReadOnlyList<InventorySecret> secrets, HashSet<string> ids, string field, ValidationErrors errors)
    {
        var settings = service.Settings;
        var library = service.Library;
        var parameters = new List<ServicePassword> { settings.Owner.Password, settings.SigningKey, settings.DatabasePassword };
        if (settings.OidcProviders is { } oidc)
        {
            parameters.Add(oidc);
        }

        foreach (var binding in parameters)
        {
            ServiceValidation.ValidatePassword(binding, secrets, ids, field, errors);
        }

        ServiceValidation.ValidatePasswordReference(library.Readback.TokenSecret, secrets, field + ".readback", errors);
        ServiceValidation.ValidatePasswordReference(library.ExportPassphraseSecret, secrets, field + ".exportPassphraseSecret", errors);
        var references = parameters.Select(binding => binding.Secret).Append(library.Readback.TokenSecret).Append(library.ExportPassphraseSecret);
        if (references.Distinct(StringComparer.Ordinal).Count() != parameters.Count + 2)
        {
            errors.Add(field, "Use separate selectors for all application, document-read and archive credentials.");
        }
    }

    private static bool Digest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);
}
