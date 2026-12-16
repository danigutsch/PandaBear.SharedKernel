namespace SharedKernel.ContentRights;

/// <summary>An audited change to a content credit.</summary>
public enum ContentCreditOperation
{
    /// <summary>The credit fields were recorded or revised.</summary>
    Record = 0,

    /// <summary>The recorded fields were approved.</summary>
    Approve = 1,

    /// <summary>The approved fields were published.</summary>
    Publish = 2,

    /// <summary>The credit was withdrawn from public output.</summary>
    Withdraw = 3,
}
