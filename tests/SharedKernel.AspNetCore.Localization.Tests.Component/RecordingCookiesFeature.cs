using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace SharedKernel.AspNetCore.Localization.Tests.Component;

/// <summary>Replaces the response cookie writer of a <see cref="HttpContext"/> with a given one.</summary>
/// <param name="cookies">The writer the response uses.</param>
internal sealed class RecordingCookiesFeature(IResponseCookies cookies) : IResponseCookiesFeature
{
    /// <inheritdoc/>
    public IResponseCookies Cookies { get; } = cookies;
}
