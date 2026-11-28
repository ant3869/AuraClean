using System.Globalization;

namespace AuraClean.Helpers;

/// <summary>
/// Theme preference. <see cref="Auto"/> follows the Windows app theme live;
/// <see cref="Light"/> and <see cref="Dark"/> are fixed.
/// </summary>
public enum ThemeMode
{
    Auto,
    Light,
    Dark,
}

/// <summary>
/// Pure theme-preference rules (no WPF dependency so they can be unit-tested on any OS).
/// Cycle order matches the design system: Auto → Light → Dark → Auto.
/// </summary>
public static class ThemeModes
{
    public const ThemeMode Default = ThemeMode.Dark;

    public static ThemeMode Normalize(ThemeMode mode) => Enum.IsDefined(mode) ? mode : Default;

    public static bool ResolveIsLight(ThemeMode mode, bool systemPrefersLight) => Normalize(mode) switch
    {
        ThemeMode.Auto => systemPrefersLight,
        ThemeMode.Light => true,
        _ => false,
    };

    public static ThemeMode Next(ThemeMode mode) => Normalize(mode) switch
    {
        ThemeMode.Auto => ThemeMode.Light,
        ThemeMode.Light => ThemeMode.Dark,
        _ => ThemeMode.Auto,
    };

    public static string Label(ThemeMode mode) => Normalize(mode) switch
    {
        ThemeMode.Auto => "Auto (system)",
        ThemeMode.Light => "Light",
        _ => "Dark",
    };
}

/// <summary>An sRGB color with 8-bit alpha, independent of any UI framework.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Rgba Transparent = new(0, 0, 0, 0);

    /// <summary>Parses <c>#RRGGBB</c> or <c>#AARRGGBB</c>.</summary>
    public static Rgba Parse(string hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);
        var digits = hex.Trim().TrimStart('#');
        if (digits.Length is not (6 or 8) ||
            !uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"'{hex}' is not a #RRGGBB or #AARRGGBB color.");
        }

        return digits.Length == 6
            ? new Rgba((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : new Rgba((byte)(value >> 16), (byte)(value >> 8), (byte)value, (byte)(value >> 24));
    }

    public override string ToString() => A == 255
        ? $"#{R:X2}{G:X2}{B:X2}"
        : $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// CSS <c>color-mix(in srgb, a p%, b)</c> with premultiplied alpha, the blend the design system
/// uses for every derived surface instead of raw opacity.
/// </summary>
public static class ColorMix
{
    public static Rgba Mix(Rgba a, double percentA, Rgba b)
    {
        var p = Math.Clamp(percentA / 100.0, 0, 1);
        double alphaA = a.A / 255.0 * p;
        double alphaB = b.A / 255.0 * (1 - p);
        var alpha = alphaA + alphaB;
        if (alpha <= 0)
            return Rgba.Transparent;

        return new Rgba(
            Channel(a.R, b.R, alphaA, alphaB, alpha),
            Channel(a.G, b.G, alphaA, alphaB, alpha),
            Channel(a.B, b.B, alphaA, alphaB, alpha),
            (byte)Math.Round(alpha * 255));
    }

    /// <summary><c>color-mix(in srgb, color p%, transparent)</c>: the same color at p% alpha.</summary>
    public static Rgba Fade(Rgba color, double percent) => Mix(color, percent, Rgba.Transparent);

    private static byte Channel(byte a, byte b, double weightA, double weightB, double alpha) =>
        (byte)Math.Round(Math.Clamp((a * weightA + b * weightB) / alpha, 0, 255));
}

/// <summary>
/// A status hue at the three strengths the design uses: <see cref="Text"/> for the label, and the
/// pill's <see cref="Fill"/> and <see cref="Line"/> (dark: Tailwind 950/40 and 900/40; light: 50 and 200).
/// </summary>
public sealed record ToneScale(Rgba Text, Rgba Fill, Rgba Line);

/// <summary>
/// Base tokens of one theme. Dark is Mission Control's palette verbatim (tailwind.config.js and
/// DESIGN.md): near-black layers base → surface → card → card-hover, hairline borders, and color
/// reserved for meaning, shown as a tint of its own hue (text on a 15% fill inside a 40% border).
/// Light has no Mission Control original; it carries the same roles on zinc neutrals.
/// <see cref="OnAccent"/> is the ink on an accent (tinted) fill.
/// </summary>
public sealed record ThemeTokens(
    Rgba Bg, Rgba Surface, Rgba Card, Rgba CardHover,
    Rgba Bd, Rgba BdSubtle, Rgba BdStrong, Rgba BdStronger,
    Rgba Fg, Rgba FgMuted, Rgba FgDim,
    Rgba Accent, Rgba OnAccent,
    Rgba Info, Rgba Ok, Rgba Warn, Rgba Err, Rgba Violet, Rgba Teal, Rgba Sky,
    ToneScale AccentTone, ToneScale OkTone, ToneScale WarnTone, ToneScale ErrTone,
    Rgba Shadow)
{
    private static Rgba P(string hex) => Rgba.Parse(hex);

    // Dark pill fills/lines are Tailwind 950 at 40% and 900 at 40%, exactly as Mission Control's pills.
    private static ToneScale DarkTone(string text, string c950, string c900) =>
        new(P(text), ColorMix.Fade(P(c950), 40), ColorMix.Fade(P(c900), 40));

    public static readonly ThemeTokens Dark = new(
        Bg: P("#0B0B0D"), Surface: P("#0F0F12"), Card: P("#141417"), CardHover: P("#1A1A1E"),
        Bd: P("#1E1E24"), BdSubtle: P("#17171C"), BdStrong: P("#2A2A32"), BdStronger: P("#3A3A46"),
        Fg: P("#E4E4E8"), FgMuted: P("#7A7A8A"), FgDim: P("#4A4A58"),
        Accent: P("#60A5FA"), OnAccent: P("#60A5FA"),
        Info: P("#60A5FA"), Ok: P("#4ADE80"), Warn: P("#FBBF24"), Err: P("#F87171"),
        Violet: P("#A78BFA"), Teal: P("#2DD4BF"), Sky: P("#38BDF8"),
        AccentTone: DarkTone("#93C5FD", "#172554", "#1E3A8A"),
        OkTone: DarkTone("#4ADE80", "#052E16", "#14532D"),
        WarnTone: DarkTone("#FCD34D", "#451A03", "#78350F"),
        ErrTone: DarkTone("#F87171", "#450A0A", "#7F1D1D"),
        Shadow: new Rgba(0, 0, 0, 46));

    public static readonly ThemeTokens Light = new(
        Bg: P("#F4F4F5"), Surface: P("#FAFAFA"), Card: P("#FFFFFF"), CardHover: P("#F0F0F3"),
        Bd: P("#E4E4E7"), BdSubtle: P("#ECECEF"), BdStrong: P("#D4D4D8"), BdStronger: P("#A1A1AA"),
        Fg: P("#18181B"), FgMuted: P("#52525B"), FgDim: P("#71717A"),
        Accent: P("#1D4ED8"), OnAccent: P("#1D4ED8"),
        Info: P("#1D4ED8"), Ok: P("#15803D"), Warn: P("#B45309"), Err: P("#B91C1C"),
        Violet: P("#6D28D9"), Teal: P("#0F766E"), Sky: P("#0369A1"),
        AccentTone: new(P("#1D4ED8"), P("#EFF6FF"), P("#BFDBFE")),
        OkTone: new(P("#15803D"), P("#F0FDF4"), P("#BBF7D0")),
        WarnTone: new(P("#B45309"), P("#FFFBEB"), P("#FDE68A")),
        ErrTone: new(P("#B91C1C"), P("#FEF2F2"), P("#FECACA")),
        Shadow: new Rgba(0, 0, 0, 20));
}

/// <summary>Every resource value one theme needs, keyed by resource key.</summary>
public sealed record ThemeResourceSet(
    IReadOnlyDictionary<string, Rgba> Colors,
    IReadOnlyDictionary<string, Rgba> Brushes,
    IReadOnlyDictionary<string, Rgba[]> Gradients);

/// <summary>
/// Expands <see cref="ThemeTokens"/> into AuraClean's resource keys (surfaces, tinted tone fills,
/// pills, legacy keys existing views consume) and MaterialDesign's own brushes so its controls match.
/// </summary>
public static class ThemePalette
{
    public static ThemeResourceSet Build(bool light) => Build(light ? ThemeTokens.Light : ThemeTokens.Dark);

    public static ThemeResourceSet Build(ThemeTokens t)
    {
        static Rgba F(Rgba c, double p) => ColorMix.Fade(c, p);

        // The glow: a hue's text on a 15% fill of itself inside a 40% border; 25% on hover.
        static Rgba Tint(Rgba tone) => F(tone, 15);
        static Rgba Line(Rgba tone) => F(tone, 40);
        static Rgba Strong(Rgba tone) => F(tone, 25);

        var colors = new Dictionary<string, Rgba>
        {
            ["AuraBgColor"] = t.Bg,
            ["AuraSurfaceColor"] = t.Card,
            ["AuraSurfaceLightColor"] = t.CardHover,
            ["AuraSurfaceElevatedColor"] = t.CardHover,
            ["AuraVioletColor"] = t.Violet,
            ["AuraVioletDarkColor"] = t.Violet,
            ["AuraVioletLightColor"] = t.Violet,
            ["AuraAccentColor"] = t.Accent,
            ["AuraAccentSoftColor"] = t.Accent,
            ["AuraCyanColor"] = t.Teal,
            ["AuraBlueColor"] = t.Info,
            ["AuraMintColor"] = t.Ok,
            ["AuraAmberColor"] = t.Warn,
            ["AuraCoralColor"] = t.Err,
            ["AuraCriticalColor"] = t.Err,
            ["AuraTextBrightColor"] = t.Fg,
            ["AuraTextColor"] = t.Fg,
            ["AuraTextDimColor"] = t.FgMuted,
            ["AuraTextMutedColor"] = t.FgDim,
            ["AuraBorderColor"] = t.Bd,
            ["AuraBorderSubtleColor"] = t.BdSubtle,
            ["AuraShadowColor"] = t.Shadow,
        };

        var brushes = new Dictionary<string, Rgba>
        {
            // Surfaces: base < surface (shell) < card < card-hover (active)
            ["AuraBackground"] = t.Bg,
            ["AuraBgSubtle"] = t.Surface,
            ["AuraBgElev"] = t.CardHover,
            ["AuraSurface"] = t.Card,
            ["AuraSurfaceLight"] = t.CardHover,
            ["AuraSurfaceElevated"] = t.CardHover,
            ["AuraCardBackground"] = t.Card,
            ["AuraCardBorder"] = t.Bd,
            ["AuraCardHoverBorder"] = t.BdStrong,
            ["AuraShellBackground"] = t.Surface,
            ["AuraHoverBackground"] = t.Card,
            ["AuraHoverBorder"] = t.BdStrong,
            ["AuraActiveBackground"] = t.CardHover,
            ["AuraActiveBorder"] = t.Bd,
            ["AuraInputBackground"] = t.Bg,
            ["AuraFocusRing"] = F(t.Accent, 50),
            ["AuraSelection"] = F(t.Accent, 30),
            ["AuraRowHover"] = t.CardHover,
            ["AuraRowDivider"] = t.Bd,
            ["AuraTableHeader"] = t.Card,
            ["AuraStatBackground"] = t.Card,
            ["AuraStatBorder"] = t.Bd,
            ["AuraPageIconBackground"] = Rgba.Transparent,
            ["AuraPageIconBorder"] = Rgba.Transparent,
            ["AuraOnAccent"] = t.OnAccent,
            ["AuraCheckBorder"] = t.FgDim,
            ["AuraLinkBorder"] = Line(t.Accent),
            ["AuraSelectedBackground"] = F(t.Accent, 8),

            // Neutral buttons: card fill, hairline, secondary text (bright on hover)
            ["AuraButtonBackground"] = t.Card,
            ["AuraButtonHoverBackground"] = t.CardHover,
            ["AuraButtonBorder"] = t.Bd,
            ["AuraButtonHoverBorder"] = t.BdStrong,

            ["AuraGroupHeaderBackground"] = t.Card,
            ["AuraGroupHeaderHover"] = t.CardHover,

            // Tinted (glow) buttons
            ["AuraAccentTint"] = Tint(t.Accent),
            ["AuraAccentLine"] = Line(t.Accent),
            ["AuraAccentStrong"] = Strong(t.Accent),
            ["AuraOkTint"] = Tint(t.Ok),
            ["AuraOkLine"] = Line(t.Ok),
            ["AuraOkStrong"] = Strong(t.Ok),
            ["AuraWarnTint"] = Tint(t.Warn),
            ["AuraWarnLine"] = Line(t.Warn),
            ["AuraWarnStrong"] = Strong(t.Warn),
            ["AuraErrTint"] = Tint(t.Err),
            ["AuraErrLine"] = Line(t.Err),
            ["AuraErrStrong"] = Strong(t.Err),
            ["AuraInfoTint"] = Tint(t.Info),
            ["AuraInfoLine"] = Line(t.Info),
            ["AuraInfoStrong"] = Strong(t.Info),
            ["AuraVioletTint"] = Tint(t.Violet),
            ["AuraVioletLine"] = Line(t.Violet),
            ["AuraVioletStrong"] = Strong(t.Violet),

            // Pills: tone text on the 950/40 fill inside a 900/40 line
            ["AuraAccentTagText"] = t.AccentTone.Text,
            ["AuraAccentPillFill"] = t.AccentTone.Fill,
            ["AuraAccentPillLine"] = t.AccentTone.Line,
            ["AuraOkTagText"] = t.OkTone.Text,
            ["AuraOkPillFill"] = t.OkTone.Fill,
            ["AuraOkPillLine"] = t.OkTone.Line,
            ["AuraWarnTagText"] = t.WarnTone.Text,
            ["AuraWarnPillFill"] = t.WarnTone.Fill,
            ["AuraWarnPillLine"] = t.WarnTone.Line,
            ["AuraErrTagText"] = t.ErrTone.Text,
            ["AuraErrPillFill"] = t.ErrTone.Fill,
            ["AuraErrPillLine"] = t.ErrTone.Line,
            ["AuraInfoTagText"] = t.AccentTone.Text,
            ["AuraInfoPillFill"] = t.AccentTone.Fill,
            ["AuraInfoPillLine"] = t.AccentTone.Line,

            // Segmented control / filter chips: the selected chip glows in the accent
            ["AuraSegmentBorder"] = t.Bd,
            ["AuraSegmentHoverBorder"] = t.BdStrong,
            ["AuraSegmentHoverBackground"] = t.Card,
            ["AuraSegmentActiveBorder"] = Line(t.Accent),
            ["AuraSegmentActiveBackground"] = Tint(t.Accent),

            // Banners (toast recipe: 950 fill, 900 line)
            ["AuraWarnBannerBackground"] = t.WarnTone.Fill,
            ["AuraWarnBannerBorder"] = t.WarnTone.Line,
            ["AuraErrBannerBackground"] = t.ErrTone.Fill,
            ["AuraErrBannerBorder"] = t.ErrTone.Line,
            ["AuraPrimaryHoverOverlay"] = F(t.Accent, 10),
            ["AuraScrollThumb"] = t.BdStrong,
            ["AuraScrollThumbHover"] = t.BdStronger,

            // Text: primary / secondary / muted (muted is Mission Control's recessive label gray)
            ["AuraTextBright"] = t.Fg,
            ["AuraTextPrimary"] = t.Fg,
            ["AuraTextSecondary"] = t.FgMuted,
            ["AuraTextMuted"] = t.FgDim,

            ["AuraBorder"] = t.Bd,
            ["AuraBorderSubtle"] = t.BdSubtle,

            // Accents: blue = info / links / selection, purple = extras, teal = knowledge
            ["AuraAccent"] = t.Accent,
            ["AuraAccentSoft"] = t.Accent,
            ["AuraAccentPurple"] = t.Violet,
            ["AuraAccentLight"] = t.Accent,
            ["AuraOk"] = t.Ok,
            ["AuraWarn"] = t.Warn,
            ["AuraErr"] = t.Err,
            ["AuraInfo"] = t.Info,
            ["AuraAccentTeal"] = t.Teal,
            ["AuraSuccess"] = t.Ok,
            ["AuraAmber"] = t.Warn,
            ["AuraWarning"] = t.Warn,
            ["AuraDanger"] = t.Err,
            ["AuraCritical"] = t.Err,

            // Named hues for per-item coloring (dashboard stat and info icons)
            ["AuraHueCoral"] = t.Err,
            ["AuraHueSky"] = t.Sky,
            ["AuraHueMint"] = t.Ok,
            ["AuraHueAmber"] = t.Warn,
            ["AuraHueViolet"] = t.Violet,

            // Legacy overlay, badge and severity keys used by existing views
            ["AuraAccentPurpleSemi"] = Tint(t.Violet),
            ["AuraAccentTealSemi"] = Tint(t.Teal),
            ["AuraAmberSemi"] = Tint(t.Warn),
            ["AuraCoralSemi"] = Tint(t.Err),
            ["AuraIconBadgeBg"] = t.Card,
            ["AuraNeutralBadge"] = t.CardHover,
            ["AuraOverlayLight"] = t.CardHover,
            ["AuraOverlaySubtle"] = F(t.CardHover, 66),
            ["AuraOverlayFaint"] = F(t.Card, 60),
            ["AuraTrackBg"] = t.CardHover,
            ["AuraSuccessBadge"] = t.OkTone.Fill,
            ["AuraSuccessTint"] = t.OkTone.Fill,
            ["AuraWarningBadge"] = t.WarnTone.Fill,
            ["AuraCriticalBadge"] = t.ErrTone.Fill,
            ["AuraInfoBadge"] = t.AccentTone.Fill,
            ["AuraAccentPurpleBadge"] = Tint(t.Violet),
            ["AuraAccentTealBadge"] = Tint(t.Teal),
            ["AuraAmberBadge"] = t.WarnTone.Fill,
            ["AuraBlueBadge"] = t.AccentTone.Fill,
            ["AuraCriticalSeverity"] = Strong(t.Err),
            ["AuraCoralSeverity"] = Strong(t.Err),
            ["AuraAmberSeverity"] = Strong(t.Warn),
            ["AuraSuccessSeverity"] = Strong(t.Ok),

            // MaterialDesign controls (ComboBox, TextBox, ListView, tooltips, cards)
            ["MaterialDesign.Brush.Background"] = t.Bg,
            ["MaterialDesignPaper"] = t.Bg,
            ["MaterialDesign.Brush.Foreground"] = t.Fg,
            ["MaterialDesignBody"] = t.Fg,
            ["MaterialDesign.Brush.ForegroundLight"] = t.FgMuted,
            ["MaterialDesignBodyLight"] = t.FgMuted,
            ["MaterialDesign.Brush.Card.Background"] = t.Card,
            ["MaterialDesignCardBackground"] = t.Card,
            ["MaterialDesign.Brush.Card.Border"] = t.Bd,
            ["MaterialDesign.Brush.ToolTip.Background"] = t.CardHover,
            ["MaterialDesignToolTipBackground"] = t.CardHover,
            ["MaterialDesign.Brush.Separator.Background"] = t.Bd,
            ["MaterialDesignDivider"] = t.Bd,
            ["MaterialDesign.Brush.TextBox.Border"] = t.Bd,
            ["MaterialDesignTextBoxBorder"] = t.Bd,
            ["MaterialDesign.Brush.TextBox.OutlineBorder"] = t.Bd,
            ["MaterialDesign.Brush.TextBox.OutlineInactiveBorder"] = t.Bd,
            ["MaterialDesign.Brush.TextBox.HoverBorder"] = t.BdStrong,
            ["MaterialDesign.Brush.TextBox.HoverBackground"] = t.Card,
            ["MaterialDesign.Brush.TextBox.FilledBackground"] = t.Bg,
            ["MaterialDesign.Brush.ComboBox.Border"] = t.Bd,
            ["MaterialDesign.Brush.ComboBox.OutlineBorder"] = t.Bd,
            ["MaterialDesign.Brush.ComboBox.OutlineInactiveBorder"] = t.Bd,
            ["MaterialDesign.Brush.ComboBox.HoverBorder"] = t.BdStrong,
            ["MaterialDesign.Brush.ComboBox.HoverBackground"] = t.Card,
            ["MaterialDesign.Brush.ComboBox.FilledBackground"] = t.Bg,
            ["MaterialDesign.Brush.ComboBox.Popup.DarkBackground"] = t.Surface,
            ["MaterialDesign.Brush.ComboBox.Popup.LightBackground"] = t.Surface,
            ["MaterialDesign.Brush.ComboBox.Popup.DarkForeground"] = t.Fg,
            ["MaterialDesign.Brush.ComboBox.Popup.LightForeground"] = t.Fg,
            ["MaterialDesign.Brush.ListView.Hover"] = t.CardHover,
            ["MaterialDesign.Brush.ListView.Selected"] = t.CardHover,
            ["MaterialDesign.Brush.ListView.Separator"] = t.Bd,
            ["MaterialDesign.Brush.ListBoxItem.Selected"] = t.CardHover,
            ["MaterialDesign.Brush.DataGrid.RowHoverBackground"] = t.CardHover,
            ["MaterialDesign.Brush.DataGrid.Selected"] = t.CardHover,
            ["MaterialDesign.Brush.DataGrid.Border"] = t.Bd,
            ["MaterialDesign.Brush.DataGrid.ColumnHeaderForeground"] = t.FgMuted,
            ["MaterialDesign.Brush.CheckBox.Off"] = t.FgDim,
            ["MaterialDesign.Brush.CheckBox.UncheckedBorder"] = t.FgDim,
            ["MaterialDesign.Brush.ToggleButton.Switch.TrackOffBackground"] = t.BdStrong,
            ["MaterialDesign.Brush.ScrollBar.Foreground"] = t.BdStrong,
            ["MaterialDesign.Brush.Chip.Background"] = t.Card,
            ["MaterialDesign.Brush.Chip.OutlineBorder"] = t.Bd,
            ["MaterialDesign.Brush.ValidationError"] = t.Err,
            ["MaterialDesignValidationErrorBrush"] = t.Err,
        };

        // Flat everywhere: Mission Control forbids gradients and glows as decoration.
        var gradients = new Dictionary<string, Rgba[]>
        {
            ["AuraGradientAccent"] = [t.Accent, t.Accent],
            ["AuraGradientVertical"] = [t.Accent, t.Accent],
            ["AuraGradientHorizontal"] = [t.Accent, t.Accent],
            ["AuraGradientWarm"] = [t.Err, t.Warn],
            ["AuraSidebarGradient"] = [t.Surface, t.Surface],
            ["AuraGradientScoreCard"] = [t.Card, t.Card, t.Card],
            ["AuraGradientLogo"] = [t.Fg, t.Fg],
            ["AuraGlowViolet"] = [Rgba.Transparent, Rgba.Transparent, Rgba.Transparent],
            ["AuraGlowHero"] = [Rgba.Transparent, Rgba.Transparent, Rgba.Transparent],
        };

        return new ThemeResourceSet(colors, brushes, gradients);
    }
}
