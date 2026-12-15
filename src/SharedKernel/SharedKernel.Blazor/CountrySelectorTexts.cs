namespace SharedKernel.Blazor;

/// <summary>The copy of a <see cref="CountrySelector"/>, in English by default. Replace any of it with <c>with</c> or an object initializer to localize it.</summary>
public sealed record CountrySelectorTexts
{
    /// <summary>Gets the text of the button while no country is chosen.</summary>
    public string Placeholder { get; init; } = "-- Select Country --";

    /// <summary>Gets the accessible name of the search box.</summary>
    public string SearchLabel { get; init; } = "Search countries";

    /// <summary>Gets the placeholder of the search box.</summary>
    public string SearchPlaceholder { get; init; } = "Search countries...";

    /// <summary>Gets the announcement when the search finds no country.</summary>
    public string NoResults { get; init; } = "No countries found";
}
