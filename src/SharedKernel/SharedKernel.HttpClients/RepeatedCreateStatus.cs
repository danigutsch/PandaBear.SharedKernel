// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

namespace SharedKernel.HttpClients;

/// <summary>Says whether the latest values of a create form are stored, when the API already has its record.</summary>
public enum RepeatedCreateStatus
{
    /// <summary>The API has no earlier version of the record that differs from the form.</summary>
    None,

    /// <summary>The API has an earlier version of the record. The latest values of the form are not stored.</summary>
    ChangesNotSaved,

    /// <summary>The API has a version of the record that this form never sent, so someone else changed it.</summary>
    ChangedByOthers
}
