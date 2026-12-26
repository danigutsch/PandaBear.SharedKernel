using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Prepares home directories with the files of an engine identity.</summary>
[SupportedOSPlatform("linux")]
internal static class EngineHome
{
    /// <summary>The directory of the installed files of the server.</summary>
    public const string Active = ".config/sharedkernel-workstation/engine";

    /// <summary>The directory of a replacement.</summary>
    public const string Transaction = ".config/sharedkernel-workstation/.engine-identity";

    /// <summary>Creates a home directory in which an identity is installed.</summary>
    public static HomeScenario With(EngineIdentity identity)
    {
        HomeScenario home = new();
        home.Install(identity);
        return home;
    }

    /// <summary>Installs an identity as the step does.</summary>
    public static void Install(this HomeScenario home, EngineIdentity identity)
    {
        EngineIdentityStore store = new(identity.Role, home.Home);
        using var lease = store.Acquire(create: true);
        store.Install(identity);
    }

    /// <summary>Moves the installed files away, as an interrupted run does, and puts those of another identity there.</summary>
    public static void Interrupt(this HomeScenario home, EngineIdentity? active)
    {
        Directory.Move(home.PathOf(Active), home.PathOf($"{Transaction}/previous"));
        if (active is null)
        {
            return;
        }

        Directory.CreateDirectory(home.PathOf(Active), HomeFileModes.OwnerOnlyDirectory);
        foreach (var (name, content) in active.Files)
        {
            home.WithInstalled($"{Active}/{name}", content, HomeFileModes.OwnerOnly);
        }
    }

    /// <summary>Creates a store that cannot exchange two directories, and whose disk is full before the new files become active.</summary>
    public static EngineIdentityStore FullDisk(EngineRole role, string root) => new(role, root)
    {
        Exchange = static (_, _) => false,
        Move = static (source, target) =>
        {
            if (source.EndsWith("pending", StringComparison.Ordinal))
            {
                throw new IOException("The disk is full.");
            }

            Directory.Move(source, target);
        },
    };
}
