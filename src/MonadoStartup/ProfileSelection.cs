namespace Monado.Startup;

/// <summary>
/// An operator profile presented for selection. Profiles carry display and
/// accessibility metadata only — never credentials.
/// </summary>
public sealed record OperatorProfile(
    string Id,
    string DisplayName,
    AccountLinkState AccountLink,
    string AutomationId)
{
    /// <summary>Text announced to screen readers when the profile receives focus.</summary>
    public string ToAnnouncement(int position, int total) =>
        $"{DisplayName}, profile {position} of {total}. {AccountLink.ToAnnouncement()}";
}

/// <summary>
/// Keyboard-navigable, screen-reader-friendly selection model over the
/// available operator profiles. Navigation wraps at both ends.
/// </summary>
public sealed class ProfileSelectionModel
{
    private readonly IReadOnlyList<OperatorProfile> _profiles;
    private int _focusedIndex;

    public ProfileSelectionModel(IReadOnlyList<OperatorProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        if (profiles.Count == 0)
        {
            throw new ArgumentException("At least one profile is required.", nameof(profiles));
        }

        _profiles = profiles;
        _focusedIndex = 0;
    }

    public IReadOnlyList<OperatorProfile> Profiles => _profiles;

    public OperatorProfile Focused => _profiles[_focusedIndex];

    /// <summary>Announcement for the currently focused profile (1-based position).</summary>
    public string FocusedAnnouncement => Focused.ToAnnouncement(_focusedIndex + 1, _profiles.Count);

    public OperatorProfile MoveNext()
    {
        _focusedIndex = (_focusedIndex + 1) % _profiles.Count;
        return Focused;
    }

    public OperatorProfile MovePrevious()
    {
        _focusedIndex = (_focusedIndex - 1 + _profiles.Count) % _profiles.Count;
        return Focused;
    }

    public OperatorProfile Select() => Focused;
}
