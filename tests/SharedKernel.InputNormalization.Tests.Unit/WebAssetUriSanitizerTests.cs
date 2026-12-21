using SharedKernel.Testing;

namespace SharedKernel.InputNormalization.Tests.Unit;

/// <summary>
/// Unit tests for WebAssetUriSanitizer.NormalizeRootRelativeOrHttps, which accepts only root-relative and HTTPS asset URIs.
/// </summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.InputNormalizationCapability)]
public sealed class WebAssetUriSanitizerTests
{
    [Theory]
    [InlineData("https://cdn.example.test/logo.svg", "https://cdn.example.test/logo.svg")]
    [InlineData("  /images/logo.svg  ", "/images/logo.svg")]
    public void NormalizeRootRelativeOrHttps_accepts_safe_uris(string candidate, string expected)
    {
        // Arrange
        const int maxLength = 2048;

        // Act
        var normalized = WebAssetUriSanitizer.NormalizeRootRelativeOrHttps(candidate, maxLength);
        var uri = WebAssetUriSanitizer.ToRootRelativeOrHttpsUri(candidate, maxLength);

        // Assert
        normalized.ShouldBe(expected);
        uri.ShouldNotBeNull().OriginalString.ShouldBe(expected);
    }

    [Theory]
    [InlineData("http://example.test/logo.svg")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/svg+xml;base64,PHN2Zy8+")]
    [InlineData("//cdn.example.test/logo.svg")]
    [InlineData("https://user:password@cdn.example.test/logo.svg")]
    [InlineData("https://cdn.example.test\\logo.svg")]
    [InlineData("logo.svg")]
    [InlineData("/images/my logo.svg")]
    [InlineData("/images/my\u00A0logo.svg")]
    [InlineData("/images/my\u2003logo.svg")]
    [InlineData("/images\\logo.svg")]
    [InlineData("/images/logo\0.svg")]
    [InlineData("https://cdn.example.test/logo\0.svg")]
    [InlineData("https://cdn.example.test/logo\u001F.svg")]
    public void NormalizeRootRelativeOrHttps_rejects_unsafe_uris(string candidate)
    {
        // Arrange
        const int maxLength = 2048;

        // Act
        var normalized = WebAssetUriSanitizer.NormalizeRootRelativeOrHttps(candidate, maxLength);
        var uri = WebAssetUriSanitizer.ToRootRelativeOrHttpsUri(candidate, maxLength);

        // Assert
        normalized.ShouldBeNull();
        uri.ShouldBeNull();
    }

    [Fact]
    public void NormalizeRootRelativeOrHttps_rejects_overlong_URI()
    {
        // Arrange
        const int maxLength = 2048;
        var candidate = $"/{new string('a', maxLength)}";

        // Act
        var normalized = WebAssetUriSanitizer.NormalizeRootRelativeOrHttps(candidate, maxLength);

        // Assert
        normalized.ShouldBeNull();
    }

    [Fact]
    public void NormalizeRootRelativeOrHttps_rejects_a_lone_surrogate_instead_of_throwing()
    {
        // Arrange
        // WHY: Lone surrogates are built in code: attribute arguments are stored as UTF-8 and would arrive as U+FFFD.
        const int maxLength = 2048;
        string[] candidates = ["/images/\uD800.svg", "/images/\uDC00", "https://cdn.example.test/\uD83D"];

        // Act
        var normalized = candidates.Select(static candidate => WebAssetUriSanitizer.NormalizeRootRelativeOrHttps(candidate, maxLength)).ToList();

        // Assert
        normalized.ShouldBe([null, null, null]);
    }

    [Fact]
    public void NormalizeRootRelativeOrHttps_keeps_a_valid_surrogate_pair()
    {
        // Arrange
        const int maxLength = 2048;
        const string candidate = "/images/😀.svg";

        // Act
        var normalized = WebAssetUriSanitizer.NormalizeRootRelativeOrHttps(candidate, maxLength);

        // Assert
        normalized.ShouldBe(candidate);
    }

    [Theory]
    [InlineData("data:image/png;base64,iVBORw0KGgo=")]
    [InlineData("data:image/jpeg;base64,/9j/")]
    [InlineData("data:image/webp;base64,UklGRgAAAABXRUJQ")]
    public void NormalizeRasterDataImage_accepts_png_jpeg_and_webp_whose_bytes_match_the_declared_type(string candidate)
    {
        // Arrange
        const int maxLength = 4096;

        // Act
        var normalized = WebAssetUriSanitizer.NormalizeRasterDataImage(candidate, maxLength);

        // Assert
        normalized.ShouldBe(candidate);
    }

    [Theory]
    [InlineData("data:image/svg+xml;base64,PHN2Zy8+")]
    [InlineData("data:image/gif;base64,R0lGODlh")]
    [InlineData("data:image/webp;base64,UklGRgAAAABXQVZF")]
    [InlineData("data:text/html;base64,PGI+")]
    [InlineData("data:image/png;base64,/9j/")]
    [InlineData("data:image/jpeg;base64,iVBORw0KGgo=")]
    [InlineData("data:image/png;charset=utf-8;base64,iVBORw0KGgo=")]
    [InlineData("data:image/png,iVBORw0KGgo=")]
    [InlineData("DATA:image/png;base64,iVBORw0KGgo=")]
    [InlineData("data:image/png;base64,iVBORw0KGgo")]
    [InlineData("data:image/png;base64,iVBO Rw0KGgo=")]
    [InlineData("data:image/png;base64,iVBORw0KGgo=\n")]
    [InlineData("data:image/png;base64,")]
    [InlineData("https://cdn.example.test/logo.png")]
    [InlineData("/logo.png")]
    public void NormalizeRasterDataImage_rejects_other_types_mismatched_bytes_and_malformed_payloads(string candidate)
    {
        // Arrange
        const int maxLength = 4096;

        // Act
        var normalized = WebAssetUriSanitizer.NormalizeRasterDataImage(candidate, maxLength);

        // Assert
        normalized.ShouldBeNull();
    }

    [Fact]
    public void NormalizeRasterDataImage_rejects_a_URI_longer_than_the_limit_and_null()
    {
        // Arrange
        const string candidate = "data:image/png;base64,iVBORw0KGgo=";

        // Act
        var tooLong = WebAssetUriSanitizer.NormalizeRasterDataImage(candidate, candidate.Length - 1);
        var missing = WebAssetUriSanitizer.NormalizeRasterDataImage(null, 4096);

        // Assert
        tooLong.ShouldBeNull();
        missing.ShouldBeNull();
    }
}
