namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Spells what a declaration read into one comparable line.</summary>
internal static class RosterSpelling
{
    /// <summary>Spells the people of an Authentik declaration.</summary>
    internal static string Of(IReadOnlyList<AuthentikPerson> people)
        => string.Join(';', people.Select(static person => $"{person.Username} {person.DisplayName} {person.Email} {string.Join(',', person.Groups)}"));

    /// <summary>Spells the devices of an ntfy declaration with the topics each reads.</summary>
    internal static string Of(NtfyDeviceSite site)
        => string.Join(';', site.Devices.Select(static device => $"{device.Name} {device.PasswordReference} {string.Join(',', device.Reads.Select(static read => read.Server + "/" + read.Topic))}"));
}
