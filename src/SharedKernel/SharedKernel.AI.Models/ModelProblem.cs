namespace SharedKernel.AI.Models;

/// <summary>Why a model cannot be used, or why a request to it failed.</summary>
public enum ModelProblem
{
    /// <summary>The model costs money and only free models can be used.</summary>
    NotFree,

    /// <summary>The model does not protect prompts and answers as much as required.</summary>
    DataNotProtected,

    /// <summary>The model does not call tools and the request needs them.</summary>
    NoToolCalls,

    /// <summary>The provider does not offer the model, or not under the demanded rules.</summary>
    NotOffered,

    /// <summary>The provider refuses the key, or the key cannot use the model.</summary>
    KeyRefused,

    /// <summary>The provider wants to be paid first.</summary>
    PaymentRequired,

    /// <summary>A limit on requests or tokens is reached.</summary>
    RateLimited,

    /// <summary>The provider does not answer, or fails on its side.</summary>
    Unavailable,

    /// <summary>The provider refuses the request itself, for example because it is longer than the model can read.</summary>
    RequestRefused,

    /// <summary>The answer does not follow the format.</summary>
    InvalidAnswer,

    /// <summary>The provider reported a cost although only free models can be used.</summary>
    Charged,
}
