using System.Text.Json;
using static SharedKernel.DevContainers.ResourceBudgetGuard;

namespace SharedKernel.DevContainers;

/// <summary>Writes the JSON report of a run within resource limits.</summary>
internal static class ResourceBudgetReport
{
    /// <summary>Writes the report.</summary>
    public static void Write(Stream stream, Report report, ResourceBudgetLimits limits, TimeSpan interval)
    {
        using var json = new Utf8JsonWriter(stream);
        json.WriteStartObject();
        json.WriteNumber("schemaVersion", 1);
        json.WriteString("reason", report.Reason.ToString());
        json.WriteBoolean("childStarted", report.Started);
        WriteNumber(json, "childExitCode", report.ExitCode);
        json.WriteNumber("sampleCount", report.SampleCount);
        json.WriteStartObject("limits");
        json.WriteNumber("minimumHostMemoryBytes", limits.MinimumHostMemoryBytes);
        WriteNumber(json, "minimumCgroupHeadroomBytes", limits.MinimumCgroupHeadroomBytes);
        json.WriteNumber("minimumScratchBytes", limits.MinimumScratchBytes);
        json.WriteNumber("sampleSeconds", (long)interval.TotalSeconds);
        json.WriteBoolean("rejectMemoryFilesystem", limits.RejectMemoryBackedScratch);
        WriteNumber(json, "maximumMemoryPressurePercent", limits.MaximumMemoryPressurePercent);
        json.WriteNumber("pressureSamples", limits.ConsecutivePressureSamples);
        json.WriteEndObject();
        WriteSample(json, "initial", report.InitialSample);
        WriteSample(json, "latest", report.LastSample);
        if (report.Cleanup is { } cleanup)
        {
            json.WriteStartObject("cleanup");
            json.WriteBoolean("observationComplete", cleanup.ObservationComplete);
            json.WriteNumber("observedProcesses", cleanup.ObservedProcesses);
            json.WriteNumber("remainingObservedProcesses", cleanup.RemainingObservedProcesses);
            if (cleanup.PodmanTeardown is { } teardown)
            {
                json.WriteString("isolatedPodmanTeardown", teardown.ToString());
            }
            json.WriteEndObject();
        }
        else
        {
            json.WriteNull("cleanup");
        }

        json.WriteEndObject();
    }

    private static void WriteSample(Utf8JsonWriter json, string field, Sample sample)
    {
        json.WriteStartObject(field);
        WriteNumber(json, "hostAvailableBytes", sample.HostAvailableBytes);
        WriteNumber(json, "hostShmemBytes", sample.ShmemBytes);
        json.WriteBoolean("cgroupMeasured", sample.CgroupMeasured);
        WriteNumber(json, "cgroupHeadroomBytes", sample.CgroupHeadroomBytes);
        WriteNumber(json, "scratchAvailableBytes", sample.ScratchAvailableBytes);
        json.WriteString("scratchFilesystem", sample.ScratchFilesystem);
        WriteNumber(json, "memoryPressurePercent", sample.MemoryPressurePercent);
        json.WriteEndObject();
    }

    private static void WriteNumber(Utf8JsonWriter json, string field, decimal? value)
    {
        if (value is { } number)
        {
            json.WriteNumber(field, number);
        }
        else
        {
            json.WriteNull(field);
        }
    }
}
