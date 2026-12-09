using System.Text;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the exact reviewed native identity configuration from the selected site checkout.</summary>
public static class AuthentikBlueprintFiles
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Loads authenticated UTF-8 inputs by native filename for the server and worker.</summary>
    /// <param name="siteRoot">Directory containing the site YAML.</param>
    /// <param name="service">Validated Authentik service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Native blueprint snapshots or a content-free validation error.</returns>
    /// <exception cref="ArgumentNullException">The service is null.</exception>
    public static async Task<Result<IReadOnlyDictionary<string, string>>> Read(string siteRoot, AuthentikService service, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(service);
        try
        {
            var budget = 1024 * 1024;
            SortedDictionary<string, string> snapshots = new(StringComparer.Ordinal);
            foreach (var file in service.Identity.Blueprints)
            {
                var bytes = await VerifiedArtifact.Read(siteRoot, file.Path, file.Sha256, budget, ct).ConfigureAwait(false);
                budget -= bytes.Length;
                snapshots.Add(Path.GetFileName(file.Path), StrictUtf8.GetString(bytes.Span));
            }

            return Result.Ok<IReadOnlyDictionary<string, string>>(snapshots);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return Result.Error<IReadOnlyDictionary<string, string>>("The identity provider’s reviewed blueprint files could not be verified.");
        }
    }
}
