using Monado.Startup.Theming;

namespace Monado.Startup;

/// <summary>
/// The value handed to the Control Center shell when startup completes.
/// It identifies the session and selected profile; it contains no secrets
/// and grants no privileges by itself.
/// </summary>
public sealed record HandoffContext(
    string CorrelationId,
    string SelectedProfileId,
    AccountLinkState AccountLink,
    ThemeVariant Theme,
    DateTimeOffset CompletedAtUtc);
