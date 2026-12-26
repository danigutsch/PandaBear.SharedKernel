namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Creates steps whose programs never run, to test what a declaration may hold.</summary>
internal static class IdleStep
{
    private static ScriptedProcessRunner Runner => ScriptedProcessRunner.InOrder();

    /// <summary>Creates the step for system files.</summary>
    public static SystemFilesStep Of(SystemFilesDeclaration declaration) => new(declaration, "/repository", null, Runner, Runner);

    /// <summary>Creates the step for dconf keys.</summary>
    public static DconfStep Of(DconfDeclaration declaration) => new(declaration, Runner);

    /// <summary>Creates the step for the account.</summary>
    public static AccountStep Of(AccountDeclaration declaration) => new(declaration, Runner, Runner);

    /// <summary>Creates the step for one drop-in file with one setting.</summary>
    public static SystemdDropInsStep DropIn(string unit, string name, string section, string key, string value) =>
        Of(new SystemdDropInsDeclaration([new SystemdDropInEntry(unit, name, Settings(section, key, value))]));

    /// <summary>Returns the settings of a drop-in file with one key.</summary>
    public static Dictionary<string, IReadOnlyDictionary<string, string>> Settings(string section, string key, string value) =>
        new() { [section] = new Dictionary<string, string> { [key] = value } };

    /// <summary>Creates the step for drop-in files.</summary>
    public static SystemdDropInsStep Of(SystemdDropInsDeclaration declaration) => new(declaration, null, Runner, Runner);

    /// <summary>Creates the step for marker files.</summary>
    public static MarkerFilesStep Of(MarkerFilesDeclaration declaration) => new(declaration, null, Runner, Runner);

    /// <summary>Creates the step for the packages of the processor.</summary>
    public static CpuPackagesStep Of(CpuPackagesDeclaration declaration) => new(declaration, Runner, Runner);

    /// <summary>Creates the step for the virtual machine of Podman.</summary>
    public static PodmanMachineStep Of(PodmanMachineDeclaration declaration) => new(declaration, Runner);
}
