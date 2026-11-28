using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AuraClean.Helpers;
using AuraClean.Models;
using AuraClean.Services;
using AuraClean.Views.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AuraClean.ViewModels;

/// <summary>
/// Dashboard widgets: live resources, system-drive breakdown, other drives, recommendations,
/// startup apps and recent activity. Live sampling runs only while the dashboard is visible.
/// </summary>
public partial class MainViewModel
{
    private const int StorageRefreshEveryTicks = 15;
    private const int MaxInsights = 5;
    private const int MaxActivityItems = 4;
    private const int MaxStartupItems = 3;
    private const double LowDiskFreePercent = 15;
    private const double CriticalDiskFreePercent = 5;
    private const long JunkNoticeBytes = 100L * 1024 * 1024;
    private const double HighMemoryPercent = 85;
    private const int StartupNoticeCount = 3;
    private const int StaleThreatScanDays = 7;
    private const int StaleCleanDays = 30;

    private static readonly string SystemDriveRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
    private static string SystemDriveLetter => SystemDriveRoot.TrimEnd('\\');

    private DispatcherTimer? _liveTimer;
    private ResourceMonitor? _resourceMonitor;
    private int _liveTicks;
    private double _lastMemoryPercent = double.NaN;
    private double _systemDriveFreePercent = 100;
    private long _systemDriveFreeBytes;
    private DateTime? _lastThreatScan;

    public IReadOnlyList<ResourceMetric> ResourceMetrics { get; } =
    [
        new("CPU", FluentIconKind.Chip, "AuraHueViolet"),
        new("Memory", FluentIconKind.Memory, "AuraHueSky"),
        new($"Disk ({SystemDriveLetter})", FluentIconKind.Harddisk, "AuraHueMint"),
    ];

    [ObservableProperty] private string _systemDriveTitle = $"Local Disk ({SystemDriveLetter})";
    [ObservableProperty] private string _systemDriveUsedDisplay = "—";
    [ObservableProperty] private string _systemDriveCapacityDisplay = string.Empty;
    [ObservableProperty] private string _systemDriveUsedPercentDisplay = string.Empty;
    [ObservableProperty] private Brush? _systemDriveUsedBrush;
    [ObservableProperty] private double _systemDriveTotalBytes;
    [ObservableProperty] private IReadOnlyList<StorageSegment> _storageSegments = [];
    [ObservableProperty] private IReadOnlyList<DriveSummary> _otherDrives = [];
    [ObservableProperty] private IReadOnlyList<DashboardInsight> _insights = [];
    [ObservableProperty] private IReadOnlyList<ActivityItem> _recentActivity = [];
    [ObservableProperty] private string _activitySummary = string.Empty;
    [ObservableProperty] private IReadOnlyList<StartupManagerService.StartupEntry> _topStartupEntries = [];

    private void InitializeDashboard()
    {
        CleanupHistoryService.HistoryChanged += () =>
            Application.Current?.Dispatcher.BeginInvoke(RefreshRecentActivity);
        ThemeService.ThemeChanged += (_, _) => RefreshStorage();
    }

    /// <summary>Starts live sampling when the dashboard is shown and stops it when hidden.</summary>
    public void SetDashboardLive(bool isVisible)
    {
        if (!isVisible)
        {
            _liveTimer?.Stop();
            return;
        }

        if (_liveTimer is null)
        {
            _resourceMonitor = new ResourceMonitor(SystemDriveLetter);
            // Normal priority: a Background timer starves while a scan floods the dispatcher with progress updates.
            _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _liveTimer.Tick += (_, _) => OnLiveTick();
        }

        RefreshStorage();
        RefreshRecentActivity();
        OnLiveTick();
        _liveTimer.Start();
    }

    private void OnLiveTick()
    {
        try
        {
            var sample = _resourceMonitor!.Read();
            _lastMemoryPercent = sample.MemoryPercent;
            ResourceMetrics[0].Push(sample.CpuPercent, $"{Environment.ProcessorCount} logical processors");
            ResourceMetrics[1].Push(sample.MemoryPercent, sample.MemoryTotalBytes > 0
                ? $"{FormatHelper.FormatBytes(sample.MemoryUsedBytes)} of {FormatHelper.FormatBytes(sample.MemoryTotalBytes)}"
                : string.Empty);
            ResourceMetrics[2].Push(sample.DiskActivePercent, "Active time");

            if (++_liveTicks % StorageRefreshEveryTicks == 0)
                RefreshStorage();
            RefreshTopStartup();
            RefreshInsights();
        }
        catch (Exception ex)
        {
            // Stop rather than log the same failure every second.
            _liveTimer?.Stop();
            DiagnosticLogger.Warn("MainViewModel", "Dashboard live sampling stopped", ex);
        }
    }

    // ── Storage ───────────────────────────────────────────────────────────────────────────────

    private void RefreshStorage()
    {
        try
        {
            var drive = new DriveInfo(SystemDriveRoot);
            if (drive.IsReady && drive.TotalSize > 0)
            {
                long total = drive.TotalSize, free = drive.TotalFreeSpace, used = total - free;
                double usedPercent = used * 100.0 / total;
                _systemDriveFreeBytes = free;
                _systemDriveFreePercent = 100 - usedPercent;

                SystemDriveTitle = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? $"Local Disk ({SystemDriveLetter})"
                    : $"{drive.VolumeLabel} ({SystemDriveLetter})";
                SystemDriveUsedDisplay = FormatHelper.FormatBytes(used);
                SystemDriveCapacityDisplay = $"used of {FormatHelper.FormatBytes(total)}";
                SystemDriveUsedPercentDisplay = $"{usedPercent:0}% used";
                SystemDriveUsedBrush = FindBrush(ResourceMetric.LoadToneKey(usedPercent, "AuraTextBright", warnAt: 85, errAt: 95));
                SystemDriveTotalBytes = total;

                var parts = ComputeStorageBreakdown(total, used,
                    ProgramsBytesOnSystemDrive(), JunkBytesOnSystemDrive(), RecycleBinHelper.GetSize(SystemDriveRoot));
                var segments = parts
                    .Select(p => new StorageSegment(p.Name, p.Bytes, p.Bytes * 100.0 / total, FindBrush(p.BrushKey) ?? Brushes.Gray, p.Hint))
                    .ToList();
                if (!segments.SequenceEqual(StorageSegments))
                    StorageSegments = segments;
            }

            var drives = DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0 &&
                            !d.Name.Equals(SystemDriveRoot, StringComparison.OrdinalIgnoreCase))
                .Select(d =>
                {
                    double usedPercent = (d.TotalSize - d.TotalFreeSpace) * 100.0 / d.TotalSize;
                    return new DriveSummary(
                        d.Name.TrimEnd('\\'),
                        string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel,
                        usedPercent,
                        $"{FormatHelper.FormatBytes(d.TotalFreeSpace)} free of {FormatHelper.FormatBytes(d.TotalSize)}",
                        FindBrush(ResourceMetric.LoadToneKey(usedPercent, "AuraHueSky", warnAt: 85, errAt: 95)) ?? Brushes.Gray);
                })
                .ToList();
            if (!drives.SequenceEqual(OtherDrives))
                OtherDrives = drives;

            _lastThreatScan = ThreatScannerViewModel.ReadLastScanTime();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("MainViewModel", "Dashboard storage refresh failed", ex);
        }
    }

    /// <summary>
    /// Splits a drive's used space into the parts AuraClean can attribute (installed programs,
    /// cleanable junk, Recycle Bin), "Other files" for the rest, then "Free". When the estimates
    /// add up to more than the used space they are scaled down to fit. Zero-size known parts are left out.
    /// </summary>
    public static IReadOnlyList<(string Name, string BrushKey, long Bytes, string Hint)> ComputeStorageBreakdown(
        long total, long used, long programs, long junk, long recycleBin)
    {
        used = Math.Clamp(used, 0, Math.Max(0, total));
        var known = new (string Name, string BrushKey, long Bytes, string Hint)[]
        {
            ("Programs", "AuraHueViolet", Math.Max(0, programs), "Sizes reported by installed programs"),
            ("Cleanable junk", "AuraHueCoral", Math.Max(0, junk), "Found by the last System Cleaner analysis"),
            ("Recycle Bin", "AuraHueAmber", Math.Max(0, recycleBin), "Deleted files still using space"),
        };

        long knownSum = known.Sum(k => k.Bytes);
        double scale = knownSum > used && knownSum > 0 ? (double)used / knownSum : 1;
        var parts = known
            .Select(k => k with { Bytes = (long)(k.Bytes * scale) })
            .Where(k => k.Bytes > 0)
            .ToList();

        parts.Add(("Other files", "AuraHueSky", Math.Max(0, used - parts.Sum(p => p.Bytes)), "Windows, documents, media and everything else"));
        parts.Add(("Free", "AuraTrackBg", Math.Max(0, total - used), "Available space"));
        return parts;
    }

    private long ProgramsBytesOnSystemDrive()
    {
        if (!_uninstaller.IsValueCreated || !Uninstaller.HasScanned || Uninstaller.IsBusy)
            return 0;
        // Installers that don't record a location almost always install to the system drive.
        return Uninstaller.Programs
            .Where(p => IsOnSystemDrive(p.InstallLocation, whenUnknown: true))
            .Sum(p => Math.Max(0, p.EstimatedSizeKB) * 1024L);
    }

    private long JunkBytesOnSystemDrive()
    {
        if (!_cleaner.IsValueCreated || !Cleaner.HasResults || Cleaner.IsBusy)
            return 0;
        // The Recycle Bin is its own slice (measured directly), so its junk items are skipped here.
        return Cleaner.Categories
            .SelectMany(c => c.Items)
            .Where(i => i.Type != JunkType.RecycleBin && IsOnSystemDrive(i.Path, whenUnknown: false))
            .Sum(i => Math.Max(0, i.SizeBytes));
    }

    private static bool IsOnSystemDrive(string? path, bool whenUnknown) =>
        string.IsNullOrWhiteSpace(path)
            ? whenUnknown
            : path.TrimStart('"', ' ').StartsWith(SystemDriveRoot, StringComparison.OrdinalIgnoreCase);

    private static Brush? FindBrush(string key) => Application.Current?.TryFindResource(key) as Brush;

    // ── Recommendations ─────────────────────────────────────────────────────────────────────────

    private void RefreshInsights()
    {
        var inputs = new InsightInputs(
            SevereThreats: _threatScanner.IsValueCreated && ThreatScanner.HasResults ? ThreatScanner.CriticalCount + ThreatScanner.HighCount : 0,
            LastThreatScan: _lastThreatScan,
            DriveName: SystemDriveLetter,
            DriveFreePercent: _systemDriveFreePercent,
            DriveFreeBytes: _systemDriveFreeBytes,
            JunkBytes: _cleaner.IsValueCreated && Cleaner.HasResults ? Cleaner.TotalJunkSize : 0,
            MemoryPercent: _lastMemoryPercent,
            HighImpactStartup: _startupManager.IsValueCreated && StartupManager.HasScanned
                ? StartupManager.Entries.Count(e => e.IsEnabled && e.Impact == StartupManagerService.StartupImpact.High)
                : 0,
            LastCleaned: LastCleanedDate,
            Now: DateTime.Now);

        var next = BuildInsights(inputs);
        if (!next.SequenceEqual(Insights))
            Insights = next;
    }

    /// <summary>The most important things to act on, most severe first (at most five); "all good" when nothing applies.</summary>
    public static IReadOnlyList<DashboardInsight> BuildInsights(InsightInputs x)
    {
        static string Plural(int n, string word) => n == 1 ? $"{n} {word}" : $"{n} {word}s";
        var list = new List<DashboardInsight>();

        if (x.SevereThreats > 0)
            list.Add(new(FluentIconKind.ShieldAlert, "Err", $"{Plural(x.SevereThreats, "serious threat")} found",
                "Quarantine them so they can't run again", "Review", "ThreatScanner"));

        if (x.DriveFreePercent < LowDiskFreePercent)
            list.Add(new(FluentIconKind.Harddisk, x.DriveFreePercent < CriticalDiskFreePercent ? "Err" : "Warn",
                $"Drive {x.DriveName} is almost full",
                $"Only {FormatHelper.FormatBytes(x.DriveFreeBytes)} free ({x.DriveFreePercent:0}%)", "Find Large Files", "LargeFiles"));

        if (x.JunkBytes >= JunkNoticeBytes)
            list.Add(new(FluentIconKind.DeleteSweep, "Warn", $"{FormatHelper.FormatBytes(x.JunkBytes)} of junk can be removed",
                "Temporary files, caches, logs and the Recycle Bin", "Review", "Cleaner"));

        if (x.MemoryPercent >= HighMemoryPercent)
            list.Add(new(FluentIconKind.Memory, "Warn", $"Memory is {x.MemoryPercent:0}% used",
                "Close apps you aren't using, or free standby memory", "Boost RAM", "Memory"));

        if (x.LastThreatScan is null)
            list.Add(new(FluentIconKind.ShieldSearch, "Info", "No threat scan yet",
                "A quick scan checks common malware locations", "Scan", "ThreatScanner"));
        else if ((x.Now - x.LastThreatScan.Value).TotalDays >= StaleThreatScanDays)
            list.Add(new(FluentIconKind.ShieldSearch, "Info", $"Last threat scan was {(int)(x.Now - x.LastThreatScan.Value).TotalDays} days ago",
                "Scan again to stay protected", "Scan", "ThreatScanner"));

        if (x.HighImpactStartup >= StartupNoticeCount)
            list.Add(new(FluentIconKind.Power, "Info", $"{Plural(x.HighImpactStartup, "high-impact app")} start with Windows",
                "Disabling some of them speeds up sign-in", "Manage", "Startup"));

        if (x.LastCleaned == default)
            list.Add(new(FluentIconKind.Broom, "Info", "Not cleaned with AuraClean yet",
                "Review junk files and free up space", "Open Cleaner", "Cleaner"));
        else if ((x.Now - x.LastCleaned).TotalDays > StaleCleanDays)
            list.Add(new(FluentIconKind.Broom, "Info", $"Last cleanup was {(int)(x.Now - x.LastCleaned).TotalDays} days ago",
                "Junk builds up over time", "Open Cleaner", "Cleaner"));

        if (list.Count == 0)
            list.Add(new(FluentIconKind.CheckCircle, "Ok", "Everything looks good",
                "Nothing needs your attention right now", string.Empty, string.Empty));

        return list.Take(MaxInsights).ToList();
    }

    // ── Startup and activity ────────────────────────────────────────────────────────────────────

    private void RefreshTopStartup()
    {
        if (!_startupManager.IsValueCreated || !StartupManager.HasScanned)
            return;
        var top = StartupManager.Entries
            .Where(e => e.IsEnabled)
            .OrderByDescending(e => e.Impact)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxStartupItems)
            .ToList();
        if (!top.SequenceEqual(TopStartupEntries))
            TopStartupEntries = top;
    }

    private void RefreshRecentActivity()
    {
        try
        {
            var records = CleanupHistoryService.LoadHistory().Records.Where(r => !r.WasDryRun).ToList();
            var now = DateTime.Now;
            RecentActivity = records
                .OrderByDescending(r => r.Timestamp)
                .Take(MaxActivityItems)
                .Select(r => new ActivityItem(ActivityIcon(r.OperationType), r.OperationType.ToDisplayString(),
                    DescribeActivity(r.ItemCount, r.BytesFreed), FormatAgo(r.Timestamp, now)))
                .ToList();

            var summary = CleanupHistoryService.BuildSummary(records);
            ActivitySummary = records.Count == 0
                ? "Cleanups, uninstalls and boosts will appear here"
                : $"{FormatHelper.FormatBytes(summary.TotalBytesFreed)} freed across {summary.TotalOperations} operation{(summary.TotalOperations == 1 ? "" : "s")}";
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("MainViewModel", "Dashboard activity refresh failed", ex);
        }
    }

    private static string DescribeActivity(int items, long bytes)
    {
        var count = items == 1 ? "1 item" : $"{items} items";
        return bytes > 0 ? $"{count} · {FormatHelper.FormatBytes(bytes)}" : count;
    }

    /// <summary>"Just now", "5 min ago", "3 h ago", "2 d ago", then a date.</summary>
    public static string FormatAgo(DateTime when, DateTime now)
    {
        var span = now - when;
        if (span < TimeSpan.FromMinutes(1)) return "Just now";
        if (span < TimeSpan.FromHours(1)) return $"{(int)span.TotalMinutes} min ago";
        if (span < TimeSpan.FromDays(1)) return $"{(int)span.TotalHours} h ago";
        if (span < TimeSpan.FromDays(7)) return $"{(int)span.TotalDays} d ago";
        return when.ToString(when.Year == now.Year ? "MMM d" : "MMM d, yyyy");
    }

    private static FluentIconKind ActivityIcon(CleanupOperationType type) => type switch
    {
        CleanupOperationType.SystemClean => FluentIconKind.Broom,
        CleanupOperationType.BrowserClean => FluentIconKind.Web,
        CleanupOperationType.RegistryClean => FluentIconKind.Tune,
        CleanupOperationType.Uninstall => FluentIconKind.DeleteForever,
        CleanupOperationType.DuplicateRemoval => FluentIconKind.ContentDuplicate,
        CleanupOperationType.LargeFileRemoval => FluentIconKind.FileFind,
        CleanupOperationType.MemoryBoost => FluentIconKind.Memory,
        CleanupOperationType.FileShred => FluentIconKind.ShieldLock,
        CleanupOperationType.ThreatQuarantine or CleanupOperationType.ThreatDelete
            or CleanupOperationType.ManualQuarantine or CleanupOperationType.QuarantinePurge => FluentIconKind.ShieldOff,
        CleanupOperationType.EmptyFolderRemoval => FluentIconKind.FolderRemove,
        CleanupOperationType.QuarantineRestore or CleanupOperationType.LeftoverRestore => FluentIconKind.Restore,
        _ => FluentIconKind.ClockOutline,
    };
}
