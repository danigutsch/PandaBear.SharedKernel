namespace SharedKernel.Mediator.Benchmarks;

/// <summary>One timed run of a compiler arm.</summary>
/// <param name="ElapsedMilliseconds">Wall-clock time of the run.</param>
/// <param name="CpuMilliseconds">User and kernel CPU time that every thread of the process used during the run.</param>
internal readonly record struct ArmSample(double ElapsedMilliseconds, double CpuMilliseconds);
