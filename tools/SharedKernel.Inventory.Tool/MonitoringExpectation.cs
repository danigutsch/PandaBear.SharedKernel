namespace SharedKernel.Inventory.Tool;

/// <summary>The native application response a monitoring operation verifies.</summary>
internal enum MonitoringExpectation
{
    /// <summary>Browser traffic redirects to the declared identity endpoint.</summary>
    AuthorizationRedirect,
    /// <summary>The ntfy health response contains a true Boolean.</summary>
    HealthyNotification,
    /// <summary>The direct Gatus health endpoint is available.</summary>
    DirectHealth,
    /// <summary>The direct status listing challenges unauthenticated reads.</summary>
    ProtectedStatuses,
    /// <summary>The ntfy server denies an anonymous notification.</summary>
    DeniedPublication,
    /// <summary>The standby Gatus health endpoint reports its native UP state.</summary>
    HealthyStandby,
    /// <summary>The standby browser challenge retains the declared response headers.</summary>
    ProtectedStandby
}
