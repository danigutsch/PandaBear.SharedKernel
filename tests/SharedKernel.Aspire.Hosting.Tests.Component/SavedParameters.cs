using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tells whether a local run saves the generated value of a parameter to the user secrets of the AppHost.</summary>
internal static class SavedParameters
{
    // WHY: Aspire wraps the default of a parameter that it saves in an internal type; a run cannot be observed without writing the
    // user secrets of the test process.
    private const string SavingDefaultTypeName = "UserSecretsParameterDefault";

    /// <summary>Gets whether the generated value of the parameter is saved.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> when the value is saved.</returns>
    public static bool IsSavedToUserSecrets(this ParameterResource parameter) =>
        string.Equals(parameter.Default?.GetType().Name, SavingDefaultTypeName, StringComparison.Ordinal);
}
