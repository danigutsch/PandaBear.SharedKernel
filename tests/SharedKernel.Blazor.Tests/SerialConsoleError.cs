using SharedKernel.Testing;

namespace SharedKernel.Blazor.Tests;

/// <summary>
/// Test collection of every test that makes the reporter write to the process-wide standard error. It runs alone after the parallel
/// collections: when such a write coincides with the first console output of the test runner, the run sometimes never ends.
/// </summary>
[SerialTestJustification("The reporter writes to the process-wide standard error, which must not coincide with the first console output of the test runner.")]
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialConsoleError
{
    /// <summary>The collection name.</summary>
    public const string Name = "Console.Error";
}
