namespace Monado.Startup.Theming;

/// <summary>Built-in visual themes for the startup experience.</summary>
public enum ThemeVariant
{
    Light,
    Dark,
    HighContrast,
}

/// <summary>Color and typography tokens for one theme variant. Values are hex strings consumed by the GUI layer.</summary>
public sealed record ThemeTokens(
    ThemeVariant Variant,
    string Background,
    string Surface,
    string TextPrimary,
    string TextSecondary,
    string Accent,
    string FocusRing,
    string Danger)
{
    public static ThemeTokens For(ThemeVariant variant) => variant switch
    {
        ThemeVariant.Light => new(variant, "#F5F7FA", "#FFFFFF", "#14181F", "#4A5568", "#2B6CB0", "#1A4E8A", "#B42318"),
        ThemeVariant.Dark => new(variant, "#0E1116", "#161B22", "#F0F3F6", "#9BA5B0", "#58A6FF", "#8AC2FF", "#F97066"),
        ThemeVariant.HighContrast => new(variant, "#000000", "#000000", "#FFFFFF", "#FFFF00", "#00FFFF", "#FFFF00", "#FF6060"),
        _ => throw new ArgumentOutOfRangeException(nameof(variant)),
    };
}

/// <summary>
/// Animation timing tokens. When <paramref name="ReducedMotion"/> is requested
/// (system accessibility setting), all durations collapse to zero so the
/// experience presents final frames immediately.
/// </summary>
public sealed record MotionSettings(bool ReducedMotion)
{
    public TimeSpan SplashDuration => ReducedMotion ? TimeSpan.Zero : TimeSpan.FromMilliseconds(1200);
    public TimeSpan PhaseTransition => ReducedMotion ? TimeSpan.Zero : TimeSpan.FromMilliseconds(240);
    public TimeSpan FocusPulse => ReducedMotion ? TimeSpan.Zero : TimeSpan.FromMilliseconds(120);
}
