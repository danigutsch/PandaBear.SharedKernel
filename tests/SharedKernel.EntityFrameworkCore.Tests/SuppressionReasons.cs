namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>The reasons that several suppressions of these tests share.</summary>
internal static class SuppressionReasons
{
    /// <summary>The fields are disposed, through a helper that the analyzer does not follow.</summary>
    internal const string DisposeUsesCleanupHelper = "DisposeAsync passes the data source to the independent aggregate cleanup helper.";
}
