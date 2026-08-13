namespace Monado.Startup;

/// <summary>Display status of a single non-privileged readiness probe.</summary>
public enum ReadinessStatus
{
    Pending,
    Ready,
    Degraded,
    Blocked,
}

/// <summary>
/// A single readiness item shown during <see cref="StartupPhase.CheckingReadiness"/>.
/// Items describe observable state only (e.g. "governed broker reachable",
/// "policy bundle loaded", "theme assets present"); they never mutate anything.
/// </summary>
public sealed record ReadinessItem(string Id, string DisplayName, ReadinessStatus Status, string? Detail = null)
{
    public ReadinessItem With(ReadinessStatus status, string? detail = null) =>
        this with { Status = status, Detail = detail ?? Detail };
}

/// <summary>Aggregate view over all readiness items.</summary>
public static class ReadinessAggregator
{
    public static ReadinessStatus Aggregate(IReadOnlyCollection<ReadinessItem> items)
    {
        if (items.Count == 0)
        {
            return ReadinessStatus.Pending;
        }

        if (items.Any(i => i.Status == ReadinessStatus.Blocked))
        {
            return ReadinessStatus.Blocked;
        }

        if (items.Any(i => i.Status == ReadinessStatus.Pending))
        {
            return ReadinessStatus.Pending;
        }

        return items.Any(i => i.Status == ReadinessStatus.Degraded)
            ? ReadinessStatus.Degraded
            : ReadinessStatus.Ready;
    }
}
