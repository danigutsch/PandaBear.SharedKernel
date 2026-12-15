namespace SharedKernel.ObjectStorage;

/// <summary>
/// Describes an orphan that could not be deleted.
/// </summary>
/// <param name="ObjectKey">The key of the object that stayed in the store.</param>
/// <param name="FailureType">The short type name of the exception, safe for logs and metrics because it carries no message.</param>
public sealed record ObjectDeleteFailure(string ObjectKey, string FailureType);
