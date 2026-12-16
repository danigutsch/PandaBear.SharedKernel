namespace SharedKernel.Testing.Http;

/// <summary>Names where a <see cref="GatedHttpMessageHandler" /> holds a request.</summary>
public enum GatedHttpStage
{
    /// <summary>The gate holds the request before it reaches the inner handler.</summary>
    BeforeSend = 0,

    /// <summary>The inner handler answers at once and the gate holds the response on its way back to the caller.</summary>
    AfterResponse = 1,
}
