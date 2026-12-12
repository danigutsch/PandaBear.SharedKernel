using System.Net;
using System.Text.Json;

namespace SharedKernel.VictoriaMetrics.Tests.Unit;

/// <summary>Provides synthetic native instant query responses.</summary>
internal static class MetricsResponses
{
    /// <summary>Builds a native series with an evaluation timestamp distinct from its reading.</summary>
    internal static string Row(string reading, string labels = """{"observation_signal":"health","job":"node"}""") =>
        """{"metric":""" + labels + ""","value":[999,""" + JsonSerializer.Serialize(reading) + "]}";

    /// <summary>Builds a native instant query response with the supplied rows.</summary>
    internal static HttpResponseMessage Vector(params string[] rows) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"status":"success","data":{"resultType":"vector","result":[""" + string.Join(',', rows) + "]}}")
        };
}
