namespace SharedKernel.InfrastructureInventory;

/// <summary>Controls mounted-directory polling, file stability and the CPU demand of concurrent OCR jobs.</summary>
/// <param name="PollingSeconds">Interval between directory scans.</param>
/// <param name="StabilitySeconds">Time to allow an incoming scan to finish writing.</param>
/// <param name="Workers">Concurrent task workers.</param>
/// <param name="ThreadsPerWorker">Threads allocated to one OCR job.</param>
public sealed record PaperlessConsumer(int PollingSeconds, int StabilitySeconds, int Workers, int ThreadsPerWorker);
