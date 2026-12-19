namespace SharedKernel.AI.Models;

/// <summary>The providers that this package knows.</summary>
public enum ModelProviderKind
{
    /// <summary>Any server that speaks one of the formats, such as LiteLLM. Its models are declared by hand.</summary>
    Custom,

    /// <summary>Ollama on this machine. Models that run in its cloud are left out.</summary>
    Ollama,

    /// <summary>OpenRouter.</summary>
    OpenRouter,

    /// <summary>Kilo Gateway.</summary>
    Kilo,

    /// <summary>Z.ai.</summary>
    ZAi,

    /// <summary>Cloudflare Workers AI.</summary>
    Cloudflare,
}
