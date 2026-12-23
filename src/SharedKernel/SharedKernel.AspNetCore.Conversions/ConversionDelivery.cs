using System.Net;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// A conversion event with what the sender read from the visitor's request, filled only for the categories the visitor consented to.
/// It carries the visitor's address and browser identifiers: never log it or put it in an exception message.
/// </summary>
public sealed class ConversionDelivery
{
    /// <summary>Gets the event.</summary>
    public required ConversionEvent Event { get; init; }

    /// <summary>Gets the value of the visitor's <c>_ga</c> cookie, read only when <c>Analytics</c> is granted, or <see langword="null"/>.</summary>
    public string? GaCookie { get; init; }

    /// <summary>Gets the value of the visitor's <c>_fbp</c> cookie, read only when <c>Marketing</c> is granted, or <see langword="null"/>.</summary>
    public string? Fbp { get; init; }

    /// <summary>Gets the value of the visitor's <c>_fbc</c> cookie, read only when <c>Marketing</c> is granted, or <see langword="null"/>.</summary>
    public string? Fbc { get; init; }

    /// <summary>Gets the visitor's address, read only when <c>Marketing</c> is granted, or <see langword="null"/>.</summary>
    public IPAddress? ClientIp { get; init; }

    /// <summary>Gets the visitor's <c>User-Agent</c>, read only when <c>Marketing</c> is granted, or <see langword="null"/>.</summary>
    public string? UserAgent { get; init; }

    /// <summary>Gets a value indicating whether the visitor consented to <c>Marketing</c>, which advertising signals such as Google's <c>ad_user_data</c> follow.</summary>
    public bool MarketingGranted { get; init; }

    /// <summary>Gets the name of the type only, never the visitor data.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(ConversionDelivery);
}
