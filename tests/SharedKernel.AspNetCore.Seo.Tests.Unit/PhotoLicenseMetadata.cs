using System.Text.Json;

namespace SharedKernel.AspNetCore.Seo.Tests.Unit;

/// <summary>The JSON-LD that <see cref="PhotoLicenseJsonLd"/> produced, parsed so a test reads its properties by name.</summary>
internal sealed class PhotoLicenseMetadata : IDisposable
{
    private readonly JsonDocument document;

    private PhotoLicenseMetadata(string json)
    {
        Json = json;
        document = JsonDocument.Parse(json);
    }

    /// <summary>Gets the serialized JSON text.</summary>
    public string Json { get; }

    /// <summary>Gets the root object.</summary>
    public JsonElement Root => document.RootElement;

    /// <summary>Parses the JSON that was produced; fails the test when nothing was produced.</summary>
    /// <param name="json">The serialized metadata.</param>
    public static PhotoLicenseMetadata Parse(string? json) => new(json.ShouldNotBeNull());

    /// <summary>Gets the string value of the property <paramref name="name"/> of the root object.</summary>
    /// <param name="name">The property name.</param>
    public string? Text(string name) => Root.GetProperty(name).GetString();

    /// <summary>Gets the creator objects.</summary>
    public JsonElement[] Creators() => Root.GetProperty("creator").EnumerateArray().ToArray();

    /// <summary>Asserts that the root object has exactly the properties <paramref name="names"/>, in order.</summary>
    /// <param name="names">The expected property names.</param>
    public void ShouldHaveProperties(params string[] names) =>
        Root.EnumerateObject().Select(property => property.Name).ToArray().ShouldBe(names);

    /// <summary>Asserts which license terms the metadata publishes.</summary>
    /// <param name="expectedTerms">The terms address the license property holds, or null when the metadata makes no license claim.</param>
    public void ShouldPublishLicenseTerms(string? expectedTerms)
    {
        var hasLicense = Root.TryGetProperty("license", out var license);
        hasLicense.ShouldBe(expectedTerms is not null);
        (hasLicense ? license.GetString() : null).ShouldBe(expectedTerms);
    }

    /// <summary>Asserts that the serialized text contains none of <paramref name="forbidden"/>.</summary>
    /// <param name="forbidden">The text that must not be published.</param>
    public void ShouldNotDisclose(params string[] forbidden)
    {
        foreach (var text in forbidden)
        {
            Json.ShouldNotContain(text, StringComparison.Ordinal);
        }
    }

    /// <inheritdoc />
    public void Dispose() => document.Dispose();
}
