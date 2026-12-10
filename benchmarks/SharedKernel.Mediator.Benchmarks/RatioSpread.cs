namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Dispersion of the individual paired ratios of one suite.</summary>
/// <param name="Minimum">Smallest paired ratio.</param>
/// <param name="Maximum">Largest paired ratio.</param>
/// <param name="InterquartileRange">Distance between the first and third quartiles, interpolated linearly between ranks.</param>
internal sealed record RatioSpread(double Minimum, double Maximum, double InterquartileRange);
