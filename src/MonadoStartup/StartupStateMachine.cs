using Monado.Startup.Theming;

namespace Monado.Startup;

/// <summary>One recorded phase transition, kept for the session's evidence trail.</summary>
public sealed record PhaseTransition(
    string CorrelationId,
    StartupPhase From,
    StartupPhase To,
    string Reason,
    DateTimeOffset AtUtc);

/// <summary>
/// Drives the visual startup and sign-in flow:
///
///   Splash → CheckingReadiness → (ReadinessBlocked ↔) ProfileSelection
///          → AccountLinkReview → HandoffToControlCenter
///
/// The machine only sequences presentation states. Anything that would change
/// system state is expressed as a typed <see cref="BrokerRequest"/> returned to
/// the caller; the machine itself performs no authentication, credential
/// handling, or privileged operation.
/// </summary>
public sealed class StartupStateMachine
{
    private readonly List<PhaseTransition> _transitions = new();
    private readonly TimeProvider _clock;
    private OperatorProfile? _selectedProfile;

    public StartupStateMachine(string correlationId, ThemeVariant theme, MotionSettings motion, TimeProvider? clock = null)
    {
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            throw new ArgumentException("A correlation ID is required.", nameof(correlationId));
        }

        ArgumentNullException.ThrowIfNull(motion);

        CorrelationId = correlationId;
        Theme = theme;
        Motion = motion;
        _clock = clock ?? TimeProvider.System;
    }

    public string CorrelationId { get; }

    public ThemeVariant Theme { get; }

    public MotionSettings Motion { get; }

    public StartupPhase Phase { get; private set; } = StartupPhase.Splash;

    public IReadOnlyList<PhaseTransition> Transitions => _transitions;

    public OperatorProfile? SelectedProfile => _selectedProfile;

    /// <summary>Splash finished (or was skipped under reduced motion); begin showing readiness probes.</summary>
    public void BeginReadinessCheck()
    {
        Require(StartupPhase.Splash, nameof(BeginReadinessCheck));
        MoveTo(StartupPhase.CheckingReadiness, "splash complete");
    }

    /// <summary>Apply the current readiness snapshot and advance or block accordingly.</summary>
    public ReadinessStatus ApplyReadiness(IReadOnlyCollection<ReadinessItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (Phase is not (StartupPhase.CheckingReadiness or StartupPhase.ReadinessBlocked))
        {
            throw InvalidPhase(nameof(ApplyReadiness));
        }

        var aggregate = ReadinessAggregator.Aggregate(items);
        switch (aggregate)
        {
            case ReadinessStatus.Blocked when Phase != StartupPhase.ReadinessBlocked:
                MoveTo(StartupPhase.ReadinessBlocked, "one or more readiness items blocked");
                break;
            case ReadinessStatus.Ready or ReadinessStatus.Degraded:
                MoveTo(StartupPhase.ProfileSelection, $"readiness {aggregate}");
                break;
        }

        return aggregate;
    }

    /// <summary>Record the operator's profile choice and advance to the account-link review.</summary>
    public void SelectProfile(OperatorProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        Require(StartupPhase.ProfileSelection, nameof(SelectProfile));
        _selectedProfile = profile;
        MoveTo(StartupPhase.AccountLinkReview, $"profile '{profile.Id}' selected");
    }

    /// <summary>
    /// From the account-link review, express the operator's wish to link (or repair)
    /// the account as a governed broker request. The machine stays in review; the
    /// pending state is reflected when a fresh profile snapshot is rendered.
    /// </summary>
    public BrokerRequest RequestAccountLink(Uri evidenceLink)
    {
        ArgumentNullException.ThrowIfNull(evidenceLink);

        Require(StartupPhase.AccountLinkReview, nameof(RequestAccountLink));
        var profile = _selectedProfile!;
        return BrokerRequest.Create(
            CorrelationId,
            requestType: "account-link",
            ApprovalClass.OperatorApproval,
            evidenceLink,
            new Dictionary<string, string> { ["profileId"] = profile.Id });
    }

    /// <summary>
    /// Complete startup and produce the handoff context for the Control Center.
    /// Only allowed once a profile with a usable link state is selected.
    /// </summary>
    public HandoffContext CompleteHandoff()
    {
        Require(StartupPhase.AccountLinkReview, nameof(CompleteHandoff));
        var profile = _selectedProfile!;
        if (profile.AccountLink is AccountLinkState.LinkError)
        {
            throw new InvalidOperationException(
                "Cannot hand off while the selected profile's account link is in an error state.");
        }

        MoveTo(StartupPhase.HandoffToControlCenter, "handoff to Control Center");
        return new HandoffContext(CorrelationId, profile.Id, profile.AccountLink, Theme, _clock.GetUtcNow());
    }

    private void Require(StartupPhase expected, string operation)
    {
        if (Phase != expected)
        {
            throw InvalidPhase(operation);
        }
    }

    private InvalidOperationException InvalidPhase(string operation) =>
        new($"{operation} is not valid in phase {Phase}.");

    private void MoveTo(StartupPhase next, string reason)
    {
        _transitions.Add(new PhaseTransition(CorrelationId, Phase, next, reason, _clock.GetUtcNow()));
        Phase = next;
    }
}
