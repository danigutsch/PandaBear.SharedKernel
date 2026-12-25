namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Serial xUnit collection for the test that puts tokens and decoder options in the process environment.</summary>
[SerialTestJustification("The test sets process-wide token and decoder variables that a concurrently started program would inherit.")]
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DecoderEnvironmentGroup
{
    /// <summary>Identifies tests that change the environment that a decoding program inherits.</summary>
    public const string Name = "Decoder environment";
}
