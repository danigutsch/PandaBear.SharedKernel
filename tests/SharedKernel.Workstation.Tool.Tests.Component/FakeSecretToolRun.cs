namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>What one run of the program of the keyring got.</summary>
/// <param name="FileName">The program.</param>
/// <param name="Arguments">Its arguments.</param>
/// <param name="Environment">Its variables.</param>
/// <param name="Input">Its standard input.</param>
internal sealed record FakeSecretToolRun(string FileName, string[] Arguments, IReadOnlyDictionary<string, string?> Environment, byte[] Input);
