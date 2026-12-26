namespace SharedKernel.Workstation;

/// <summary>One entry of the access control list of a Windows object.</summary>
/// <param name="Account">The security identifier of the account or group.</param>
/// <param name="Rights">The rights as Windows stores them.</param>
/// <param name="IsAllowed">Whether the entry allows the rights; otherwise it denies them.</param>
/// <param name="IsForContentOnly">Whether the entry applies only to what is below the object.</param>
internal sealed record EngineAccessRule(string Account, uint Rights, bool IsAllowed, bool IsForContentOnly);
