namespace SharedKernel.Inventory.Tool;

/// <summary>The vocabulary of the placement facts, which the gates give a meaning to.</summary>
internal static class PlacementVocabulary
{
    /// <summary>The default role.</summary>
    internal const string Primary = "primary";

    /// <summary>The role of light infrastructure that lives on the appliance only as a second opinion.</summary>
    internal const string Secondary = "secondary";

    /// <summary>The pin of a service that must sit with the USB radio.</summary>
    internal const string UsbRadio = "usb_radio";

    /// <summary>The pin of a service that wants the integrated GPU that only the storage host has.</summary>
    internal const string IgpuTranscode = "igpu_transcode";

    /// <summary>The fact names that a gate reads; any other name is refused.</summary>
    internal static readonly string[] FactKeys = ["pin", "essential", "replication_primary", "addon", "automation_adjacent", "role", "proposal", "cpu_heavy", "household_facing", "pending_move", "why"];

    /// <summary>The facts that must be <c>true</c> or <c>false</c>, in the order that they are checked.</summary>
    internal static readonly string[] BooleanFacts = ["essential", "replication_primary", "automation_adjacent", "proposal", "cpu_heavy", "household_facing"];

    /// <summary>The pins that the storage host itself answers: it serves on its own address, observes itself, or binds a dataset outside the appdata root.</summary>
    internal static readonly string[] StoragePins = ["pool_data", "storage_address", "storage_local"];

    /// <summary>Every pin, in ordinal order.</summary>
    internal static readonly string[] Pins = ["igpu_transcode", "pool_data", "storage_address", "storage_local", "usb_radio"];

    /// <summary>The kinds of add-on, in ordinal order.</summary>
    internal static readonly string[] Addons = ["appliance", "community", "official"];

    /// <summary>The roles, in ordinal order.</summary>
    internal static readonly string[] Roles = ["primary", "secondary"];
}
