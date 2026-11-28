using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace AuraClean.Views.Controls;

/// <summary>
/// A glyph from Windows' own icon font: Segoe Fluent Icons on Windows 11, falling back to Segoe
/// MDL2 Assets (same code points) on Windows 10. No package, nothing bundled. Size it with
/// Width (or FontSize); color it with Foreground, which inherits like text.
/// Kind names mirror the MaterialDesign kinds they replaced, so existing markup reads the same.
/// </summary>
public sealed class FluentIcon : TextBlock
{
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(FluentIconKind), typeof(FluentIcon),
        new FrameworkPropertyMetadata(FluentIconKind.None, (d, e) => ((FluentIcon)d).Text = Glyph((FluentIconKind)e.NewValue)));

    public FluentIcon()
    {
        FontFamily = IconFont;
        FontWeight = FontWeights.Normal;
        FontStyle = FontStyles.Normal;
        FontSize = 16;
        TextAlignment = TextAlignment.Center;
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        LineHeight = FontSize;
    }

    // Decorative: the button or label next to it carries the name, so screen readers skip the
    // private-use glyph character instead of announcing it.
    protected override AutomationPeer OnCreateAutomationPeer() => new DecorativePeer(this);

    private sealed class DecorativePeer(FluentIcon owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
        protected override string GetNameCore() => string.Empty;
    }

    public FluentIconKind Kind
    {
        get => (FluentIconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public static string Glyph(FluentIconKind kind) => kind == FluentIconKind.None ? string.Empty : ((char)(int)kind).ToString();

    static FluentIcon()
    {
        // Width/Height were how MaterialDesign icons were sized; the glyph's em size follows Width,
        // and the line box follows the em size so the glyph sits centered in its slot.
        WidthProperty.OverrideMetadata(typeof(FluentIcon), new FrameworkPropertyMetadata((d, e) =>
        {
            if (e.NewValue is double width && !double.IsNaN(width) && width > 0)
                d.SetCurrentValue(FontSizeProperty, width);
        }));
        FontSizeProperty.OverrideMetadata(typeof(FluentIcon), new FrameworkPropertyMetadata((d, e) =>
            ((FluentIcon)d).LineHeight = (double)e.NewValue));
    }
}

/// <summary>Code points in Segoe Fluent Icons, each checked against a rendered glyph sheet.</summary>
public enum FluentIconKind
{
    None = 0,

    // Navigation and features
    ViewDashboard = 0xF246,
    Broom = 0xEA99,
    Web = 0xE774,
    DeleteForever = 0xE74D,
    ShieldSearch = 0xE730,
    ShieldAlert = 0xE730,
    ShieldOff = 0xE72E,
    ShieldLock = 0xF5B4,
    ShieldLockOutline = 0xF5B4,
    ShieldCheck = 0xEA18,
    ShieldCheckOutline = 0xEA18,
    ChartDonut = 0xEB05,
    ChartBar = 0xE9D2,
    ContentDuplicate = 0xE8C8,
    ContentCopy = 0xE8C8,
    Memory = 0xEEA0,
    Chip = 0xEEA1,
    Cpu64Bit = 0xEEA1,
    Lock = 0xE72E,
    FileDocument = 0xE8A5,
    CircleSmall = 0xE915,
    Gpu = 0xF211,
    Harddisk = 0xEDA2,
    HarddiskRemove = 0xEDA2,
    Power = 0xE7E8,
    RocketLaunch = 0xF42F,
    RocketLaunchOutline = 0xF42F,
    FileRestore = 0xF738,
    ClipboardTextClock = 0xE81C,
    ClipboardTextClockOutline = 0xE81C,
    DatabaseClock = 0xEE94,
    CameraOutline = 0xE722,
    Apps = 0xECAA,
    ApplicationBraces = 0xE943,
    MicrosoftWindows = 0xE770,
    Toolbox = 0xE90F,
    Tune = 0xE9E9,
    TestTube = 0xF196,
    CogOutline = 0xE713,
    Counter = 0xE8EF,

    // Files and folders
    File = 0xE7C3,
    FileFind = 0xE8A5,
    FileFindOutline = 0xE8A5,
    FileMultiple = 0xF106,
    FilePlusOutline = 0xEA1A,
    FileRemove = 0xE74D,
    FileExport = 0xEDE1,
    FileDownloadOutline = 0xE896,
    Folder = 0xE8B7,
    FolderOutline = 0xE8B7,
    FolderOpen = 0xE838,
    FolderOpenOutline = 0xE838,
    FolderPlus = 0xE8F4,
    FolderPlusOutline = 0xE8F4,
    FolderRemove = 0xE8F6,
    FolderSearch = 0xEE1A,
    PackageDown = 0xE7B8,
    PackageVariantPlus = 0xE7B8,
    PackageVariantRemove = 0xEC91,

    // Actions
    Magnify = 0xE721,
    Refresh = 0xE72C,
    Update = 0xE895,
    Restore = 0xE777,
    UndoVariant = 0xE7A7,
    DeleteRestore = 0xE7A7,
    Delete = 0xE74D,
    DeleteSweep = 0xE75C,
    ContentSave = 0xE74E,
    Export = 0xEDE1,
    DownloadMultiple = 0xE896,
    DownloadCircle = 0xE896,
    Plus = 0xE710,
    Minus = 0xE738,
    Close = 0xE711,
    Cancel = 0xE733,
    Stop = 0xE71A,
    ToggleSwitch = 0xF19F,
    FlashOutline = 0xE945,
    FlashOff = 0xF140,

    // Status
    CheckCircle = 0xE930,
    MinusCircle = 0xECC9,
    AlertCircle = 0xE783,
    Alert = 0xE7BA,
    AlertOutline = 0xE7BA,
    InformationOutline = 0xE946,
    ClockOutline = 0xE823,
    Timer = 0xE916,
    TimerOutline = 0xE916,
    TimerSandComplete = 0xE916,

    // Arrows and chrome
    ChevronDown = 0xE70D,
    ArrowUp = 0xE74A,
    TrendingUp = 0xE74A,
    TrendingDown = 0xE74B,
    ThemeLightDark = 0xE793,
    WeatherSunny = 0xE706,
    WeatherNight = 0xE708,
}
