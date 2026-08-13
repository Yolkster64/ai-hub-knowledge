namespace Monado.Startup;

/// <summary>
/// Display-only account-link status for an operator profile. The startup
/// experience renders these states; it never receives, stores, or forwards
/// credentials or connector secrets. Initiating or repairing a link is
/// expressed as a typed <see cref="BrokerRequest"/> handled elsewhere.
/// </summary>
public enum AccountLinkState
{
    NotLinked,
    LinkPending,
    Linked,
    LinkError,
}

public static class AccountLinkStateExtensions
{
    /// <summary>Text announced to screen readers for the given link state.</summary>
    public static string ToAnnouncement(this AccountLinkState state) => state switch
    {
        AccountLinkState.NotLinked => "Account not linked. Activating link will submit a governed request for approval.",
        AccountLinkState.LinkPending => "Account link request pending approval.",
        AccountLinkState.Linked => "Account linked and ready.",
        AccountLinkState.LinkError => "Account link needs attention. Activating repair will submit a governed request for approval.",
        _ => "Account link status unknown.",
    };
}
