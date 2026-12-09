namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One reserved lease as the fake server holds it, with the dashed hardware address the native API answers.</summary>
/// <param name="Mac">Hardware address in the server's own spelling.</param>
/// <param name="Ip">Reserved address.</param>
/// <param name="HostName">Host name, or <see langword="null"/>.</param>
/// <param name="Comments">Comment, or <see langword="null"/>.</param>
internal sealed record FakeTechnitiumLease(string Mac, string Ip, string? HostName, string? Comments);
