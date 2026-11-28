using System.Windows;
using System.Windows.Media;
using AuraClean.Helpers;
using AuraClean.Views.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AuraClean.ViewModels;

/// <summary>One slice of the system-drive usage bar and its legend row.</summary>
public sealed record StorageSegment(string Name, long Bytes, double Percent, Brush Brush, string Hint) : IBarSegment
{
    double IBarSegment.Value => Bytes;
    public string SizeText => FormatHelper.FormatBytes(Bytes);
    public string PercentText => $"{Percent:0.#}%";
}

/// <summary>A non-system fixed drive shown under the storage breakdown, drawn as a one-slice bar.</summary>
public sealed record DriveSummary(string Name, string Label, double UsedPercent, string Detail, Brush Brush) : IBarSegment
{
    double IBarSegment.Value => UsedPercent;
    public IReadOnlyList<IBarSegment> Bar => [this];
}

/// <summary>
/// One dashboard recommendation. Tone is Err / Warn / Info / Ok (the view picks the color);
/// ViewName is the page its action opens, empty for a row without an action.
/// </summary>
public sealed record DashboardInsight(FluentIconKind Icon, string Tone, string Title, string Detail, string ActionLabel, string ViewName)
{
    public bool HasAction => ActionLabel.Length > 0;
}

/// <summary>A recent cleanup-history row.</summary>
public sealed record ActivityItem(FluentIconKind Icon, string Title, string Detail, string When);

/// <summary>Everything the recommendation rules read, so the rules stay a pure function.</summary>
public sealed record InsightInputs(
    int SevereThreats,
    DateTime? LastThreatScan,
    string DriveName,
    double DriveFreePercent,
    long DriveFreeBytes,
    long JunkBytes,
    double MemoryPercent,
    int HighImpactStartup,
    DateTime LastCleaned,
    DateTime Now);

/// <summary>A live resource row: current reading, the last minute of samples, and a load color.</summary>
public sealed partial class ResourceMetric : ObservableObject
{
    public const int HistoryLength = 60;

    public ResourceMetric(string name, FluentIconKind icon, string hueKey)
    {
        Name = name;
        Icon = icon;
        HueKey = hueKey;
    }

    public string Name { get; }
    public FluentIconKind Icon { get; }

    /// <summary>The metric's own hue, used while the load is normal.</summary>
    public string HueKey { get; }

    [ObservableProperty] private string _value = "—";
    [ObservableProperty] private string _detail = string.Empty;
    [ObservableProperty] private double[] _history = [];
    [ObservableProperty] private Brush _brush = Brushes.Gray;

    public string AccessibleText => string.IsNullOrEmpty(Detail) ? $"{Name}: {Value}" : $"{Name}: {Value}, {Detail}";

    partial void OnValueChanged(string value) => OnPropertyChanged(nameof(AccessibleText));
    partial void OnDetailChanged(string value) => OnPropertyChanged(nameof(AccessibleText));

    public void Push(double percent, string detail)
    {
        Value = double.IsNaN(percent) ? "N/A" : $"{percent:0}%";
        Detail = detail;
        History = AppendSample(History, percent, HistoryLength);
        var key = LoadToneKey(percent, HueKey);
        if (Application.Current?.TryFindResource(key) is Brush brush)
            Brush = brush;
    }

    /// <summary>The newest <paramref name="capacity"/> samples, ending with <paramref name="value"/> (a new array).</summary>
    public static double[] AppendSample(IReadOnlyList<double> history, double value, int capacity)
    {
        int keep = Math.Clamp(history.Count, 0, Math.Max(0, capacity - 1));
        var next = new double[keep + 1];
        for (int i = 0; i < keep; i++)
            next[i] = history[history.Count - keep + i];
        next[keep] = value;
        return next;
    }

    /// <summary>Error tone at or above <paramref name="errAt"/>, warning at or above <paramref name="warnAt"/>, otherwise the normal key.</summary>
    public static string LoadToneKey(double percent, string normalKey, double warnAt = 75, double errAt = 90) =>
        double.IsNaN(percent) ? normalKey
        : percent >= errAt ? "AuraErr"
        : percent >= warnAt ? "AuraWarn"
        : normalKey;
}
