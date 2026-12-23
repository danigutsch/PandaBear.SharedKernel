namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>App identities for tests.</summary>
internal static class TestIdentities
{
    /// <summary>Creates an identity for installation 77 of App 1 with the 2048-bit key; the caller disposes it.</summary>
    public static AppIdentity Identity() => new(new AppCredentials(1, 77), GitHubAppKey.Parse(TestKeys.PrivatePem));
}
