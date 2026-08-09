namespace Monado.Startup;

/// <summary>
/// Visual phases of the Monado startup and sign-in experience.
/// These are presentation states only — no phase performs authentication,
/// credential capture, or any privileged system operation.
/// </summary>
public enum StartupPhase
{
    /// <summary>Branded splash with the startup animation.</summary>
    Splash,

    /// <summary>Non-privileged readiness probes are being displayed (broker reachability, policy bundle, theme assets).</summary>
    CheckingReadiness,

    /// <summary>One or more readiness items are blocked; the experience shows remediation guidance and cannot proceed.</summary>
    ReadinessBlocked,

    /// <summary>Accessible operator profile selection.</summary>
    ProfileSelection,

    /// <summary>Read-only review of the selected profile's account-link status.</summary>
    AccountLinkReview,

    /// <summary>Terminal phase: a handoff context has been produced for the Control Center shell.</summary>
    HandoffToControlCenter,
}
