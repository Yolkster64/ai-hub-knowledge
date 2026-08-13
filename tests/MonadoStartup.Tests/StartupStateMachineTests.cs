using Monado.Startup;
using Monado.Startup.Theming;
using Xunit;

namespace Monado.Startup.Tests;

public class StartupStateMachineTests
{
    private static readonly Uri Evidence = new("https://evidence.example/runs/123");

    private static StartupStateMachine NewMachine(bool reducedMotion = false) =>
        new("corr-001", ThemeVariant.Dark, new MotionSettings(reducedMotion));

    private static OperatorProfile Profile(string id = "ops-jp", AccountLinkState link = AccountLinkState.Linked) =>
        new(id, "JP (Operator)", link, AutomationId: $"profile-{id}");

    private static IReadOnlyCollection<ReadinessItem> AllReady() => new[]
    {
        new ReadinessItem("broker", "Governed broker reachable", ReadinessStatus.Ready),
        new ReadinessItem("policy", "Policy bundle loaded", ReadinessStatus.Ready),
        new ReadinessItem("theme", "Theme assets present", ReadinessStatus.Ready),
    };

    [Fact]
    public void Happy_path_reaches_handoff_and_records_transitions()
    {
        var machine = NewMachine();
        machine.BeginReadinessCheck();
        machine.ApplyReadiness(AllReady());
        machine.SelectProfile(Profile());
        var handoff = machine.CompleteHandoff();

        Assert.Equal(StartupPhase.HandoffToControlCenter, machine.Phase);
        Assert.Equal("corr-001", handoff.CorrelationId);
        Assert.Equal("ops-jp", handoff.SelectedProfileId);
        Assert.Equal(ThemeVariant.Dark, handoff.Theme);
        Assert.Equal(4, machine.Transitions.Count);
        Assert.All(machine.Transitions, t => Assert.Equal("corr-001", t.CorrelationId));
    }

    [Fact]
    public void Blocked_readiness_moves_to_blocked_and_can_recover()
    {
        var machine = NewMachine();
        machine.BeginReadinessCheck();

        var blocked = new[] { new ReadinessItem("broker", "Governed broker reachable", ReadinessStatus.Blocked, "timeout") };
        Assert.Equal(ReadinessStatus.Blocked, machine.ApplyReadiness(blocked));
        Assert.Equal(StartupPhase.ReadinessBlocked, machine.Phase);

        Assert.Equal(ReadinessStatus.Ready, machine.ApplyReadiness(AllReady()));
        Assert.Equal(StartupPhase.ProfileSelection, machine.Phase);
    }

    [Fact]
    public void Degraded_readiness_still_allows_profile_selection()
    {
        var machine = NewMachine();
        machine.BeginReadinessCheck();
        var degraded = new[] { new ReadinessItem("theme", "Theme assets present", ReadinessStatus.Degraded) };

        Assert.Equal(ReadinessStatus.Degraded, machine.ApplyReadiness(degraded));
        Assert.Equal(StartupPhase.ProfileSelection, machine.Phase);
    }

    [Fact]
    public void Out_of_order_operations_throw()
    {
        var machine = NewMachine();
        Assert.Throws<InvalidOperationException>(() => machine.SelectProfile(Profile()));
        Assert.Throws<InvalidOperationException>(() => machine.CompleteHandoff());
        Assert.Throws<InvalidOperationException>(() => machine.ApplyReadiness(AllReady()));
        Assert.Throws<InvalidOperationException>(() => machine.RequestAccountLink(Evidence));
    }

    [Fact]
    public void Handoff_is_refused_while_link_is_in_error()
    {
        var machine = NewMachine();
        machine.BeginReadinessCheck();
        machine.ApplyReadiness(AllReady());
        machine.SelectProfile(Profile(link: AccountLinkState.LinkError));

        Assert.Throws<InvalidOperationException>(() => machine.CompleteHandoff());
        Assert.Equal(StartupPhase.AccountLinkReview, machine.Phase);
    }

    [Fact]
    public void Null_inputs_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => new StartupStateMachine("corr", ThemeVariant.Dark, motion: null!));

        var machine = NewMachine();
        Assert.Throws<ArgumentNullException>(() => machine.ApplyReadiness(null!));

        machine.BeginReadinessCheck();
        machine.ApplyReadiness(AllReady());
        Assert.Throws<ArgumentNullException>(() => machine.SelectProfile(null!));

        machine.SelectProfile(Profile(link: AccountLinkState.NotLinked));
        Assert.Throws<ArgumentNullException>(() => machine.RequestAccountLink(null!));
    }

    [Fact]
    public void Account_link_request_is_a_typed_broker_request_with_correlation_and_evidence()
    {
        var machine = NewMachine();
        machine.BeginReadinessCheck();
        machine.ApplyReadiness(AllReady());
        machine.SelectProfile(Profile(link: AccountLinkState.NotLinked));

        var request = machine.RequestAccountLink(Evidence);

        Assert.Equal("corr-001", request.CorrelationId);
        Assert.Equal("account-link", request.RequestType);
        Assert.Equal(ApprovalClass.OperatorApproval, request.ApprovalClass);
        Assert.Equal(Evidence, request.EvidenceLink);
        Assert.Equal("ops-jp", request.Payload["profileId"]);
        Assert.Equal(StartupPhase.AccountLinkReview, machine.Phase);
    }
}

public class BrokerRequestTests
{
    private static readonly Uri Evidence = new("https://evidence.example/runs/123");

    [Theory]
    [InlineData("password")]
    [InlineData("clientSecret")]
    [InlineData("api-key")]
    [InlineData("connectionString")]
    [InlineData("PrivateKey")]
    public void Payload_keys_resembling_secrets_are_rejected(string key)
    {
        var payload = new Dictionary<string, string> { [key] = "value" };
        Assert.Throws<InvalidOperationException>(() =>
            BrokerRequest.Create("corr", "account-link", ApprovalClass.OperatorApproval, Evidence, payload));
    }

    [Fact]
    public void Benign_payload_keys_are_accepted()
    {
        var payload = new Dictionary<string, string> { ["profileId"] = "ops-jp", ["displayName"] = "JP" };
        var request = BrokerRequest.Create("corr", "account-link", ApprovalClass.OperatorApproval, Evidence, payload);
        Assert.Equal(2, request.Payload.Count);
    }

    [Fact]
    public void Correlation_id_and_request_type_are_required()
    {
        Assert.Throws<ArgumentException>(() =>
            BrokerRequest.Create(" ", "account-link", ApprovalClass.None, Evidence));
        Assert.Throws<ArgumentException>(() =>
            BrokerRequest.Create("corr", "", ApprovalClass.None, Evidence));
    }

    [Fact]
    public void Evidence_link_is_required()
    {
        Assert.Throws<ArgumentNullException>(() =>
            BrokerRequest.Create("corr", "account-link", ApprovalClass.None, evidenceLink: null!));
    }
}

public class ProfileSelectionModelTests
{
    private static ProfileSelectionModel NewModel() => new(new[]
    {
        new OperatorProfile("a", "Alice", AccountLinkState.Linked, "profile-a"),
        new OperatorProfile("b", "Bob", AccountLinkState.NotLinked, "profile-b"),
        new OperatorProfile("c", "Cleo", AccountLinkState.LinkPending, "profile-c"),
    });

    [Fact]
    public void Navigation_wraps_in_both_directions()
    {
        var model = NewModel();
        Assert.Equal("a", model.Focused.Id);
        Assert.Equal("c", model.MovePrevious().Id);
        Assert.Equal("a", model.MoveNext().Id);
        model.MoveNext();
        model.MoveNext();
        Assert.Equal("a", model.MoveNext().Id);
    }

    [Fact]
    public void Announcement_includes_position_and_link_state()
    {
        var model = NewModel();
        model.MoveNext();
        Assert.Equal(
            "Bob, profile 2 of 3. Account not linked. Activating link will submit a governed request for approval.",
            model.FocusedAnnouncement);
    }

    [Fact]
    public void Empty_profile_list_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new ProfileSelectionModel(Array.Empty<OperatorProfile>()));
    }

    [Fact]
    public void Null_profile_list_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => new ProfileSelectionModel(null!));
    }
}

public class ThemingTests
{
    [Theory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public void Every_variant_has_a_complete_token_set(ThemeVariant variant)
    {
        var tokens = ThemeTokens.For(variant);
        Assert.Equal(variant, tokens.Variant);
        foreach (var value in new[]
                 {
                     tokens.Background, tokens.Surface, tokens.TextPrimary,
                     tokens.TextSecondary, tokens.Accent, tokens.FocusRing, tokens.Danger,
                 })
        {
            Assert.Matches("^#[0-9A-Fa-f]{6}$", value);
        }
    }

    [Fact]
    public void Reduced_motion_collapses_all_durations_to_zero()
    {
        var motion = new MotionSettings(ReducedMotion: true);
        Assert.Equal(TimeSpan.Zero, motion.SplashDuration);
        Assert.Equal(TimeSpan.Zero, motion.PhaseTransition);
        Assert.Equal(TimeSpan.Zero, motion.FocusPulse);

        var full = new MotionSettings(ReducedMotion: false);
        Assert.True(full.SplashDuration > TimeSpan.Zero);
    }
}

public class ReadinessAggregatorTests
{
    [Fact]
    public void Empty_set_is_pending()
    {
        Assert.Equal(ReadinessStatus.Pending, ReadinessAggregator.Aggregate(Array.Empty<ReadinessItem>()));
    }

    [Fact]
    public void Blocked_dominates_pending_and_degraded()
    {
        var items = new[]
        {
            new ReadinessItem("a", "A", ReadinessStatus.Pending),
            new ReadinessItem("b", "B", ReadinessStatus.Blocked),
            new ReadinessItem("c", "C", ReadinessStatus.Degraded),
        };
        Assert.Equal(ReadinessStatus.Blocked, ReadinessAggregator.Aggregate(items));
    }

    [Fact]
    public void Pending_dominates_degraded_and_ready()
    {
        var items = new[]
        {
            new ReadinessItem("a", "A", ReadinessStatus.Ready),
            new ReadinessItem("b", "B", ReadinessStatus.Pending),
            new ReadinessItem("c", "C", ReadinessStatus.Degraded),
        };
        Assert.Equal(ReadinessStatus.Pending, ReadinessAggregator.Aggregate(items));
    }
}
