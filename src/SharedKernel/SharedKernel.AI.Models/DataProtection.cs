namespace SharedKernel.AI.Models;

/// <summary>What happens to prompts and answers at a provider. A higher value protects more.</summary>
public enum DataProtection
{
    /// <summary>Nothing is promised: prompts can be kept and used for training.</summary>
    None,

    /// <summary>Prompts and answers are not used for training, but can be kept.</summary>
    NoTraining,

    /// <summary>Prompts and answers are neither used for training nor kept after the request.</summary>
    ZeroRetention,
}
