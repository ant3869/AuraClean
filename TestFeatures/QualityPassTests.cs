using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AuraClean.Models;
using AuraClean.Services;
using AuraClean.ViewModels;

namespace TestFeatures;

/// <summary>
/// Regression tests for the Oct 2026 quality pass: honest memory dry-run reporting,
/// and cancellation support for the System Cleaner analyze scan and the browser scan.
/// </summary>
public static class QualityPassTests
{
    private static int _pass;
    private static int _fail;

    public static (int Pass, int Fail) Run() => RunAll();

    public static (int Pass, int Fail) RunAll()
    {
        _pass = 0;
        _fail = 0;

        Section("Memory dry run reports honest values", TestMemoryDryRunHonesty);
        SectionAsync("System Cleaner analyze honors cancellation", TestAnalyzeCancellation).GetAwaiter().GetResult();
        SectionAsync("Browser scan honors cancellation", TestBrowserScanCancellation).GetAwaiter().GetResult();
        SectionAsync("Browser scan cancellation interrupts directory-size walks", TestBrowserScanCancellationDuringDirectoryWalk).GetAwaiter().GetResult();
        Section("Memory result labels freeze at completion time, not the live Dry Run toggle", TestMemoryResultLabelsFreezeAtCompletion);
        Section("Restore point policy check reads the documented signal", TestRestorePointPolicyCheck);
        SectionAsync("File Shredder honors cancellation (now wired to a Cancel button)", TestFileShredderCancellation).GetAwaiter().GetResult();
        SectionAsync("Uninstaller leftover scan honors cancellation (now wired to a Cancel button)", TestUninstallerLeftoverScanCancellation).GetAwaiter().GetResult();
        SectionAsync("ForceDeleteService dry run is honest and protected paths stay refused", TestForceDeleteServiceSafety).GetAwaiter().GetResult();

        Section("Dashboard junk tile never claims 'Nothing to clean' without a completed scan", TestJunkTileStates);
        Section("Dashboard widgets: storage breakdown, recommendations, live samples", TestDashboardWidgets);
        Section("Pages never claim results before a scan has run", TestHonestPreScanStates);
        Section("Quick Clean confirmation cannot be disabled by the dialog setting", TestQuickCleanPromptGate);
        Section("Counts use correct singular/plural wording", TestPluralization);
        Section("Screen readers get readable names for list rows (no CLR type names or record dumps)", TestScreenReaderRowNames);
        SectionAsync("Cleaner analysis never runs its scan on the calling (UI) thread", TestAnalyzeDoesNotBlockCallerThread).GetAwaiter().GetResult();

        return (_pass, _fail);
    }

    private static void TestScreenReaderRowNames()
    {
        // Real-GUI finding: list rows without an AutomationProperties.Name are announced via the data
        // object's ToString(), so screen readers heard "AuraClean.Models.InstalledProgram" or a record dump
        // ("InfoEntry { Category = ..., Value = ... }") for every row.
        var fmt = AuraClean.Helpers.FormatHelper.FormatBytes(12_000_000);
        string[] names =
        [
            new JunkItem { Description = "Crash dump", SizeBytes = 12_000_000 }.ToString(),
            new JunkItem { Path = @"C:\x.tmp" }.ToString(),
            new JunkCategory { Name = "Crash Dumps" }.ToString(),
            new InstalledProgram { DisplayName = "7-Zip", DisplayVersion = "26.03" }.ToString(),
            new InstalledProgram { DisplayName = "9Remote" }.ToString(),
            new FileShredderViewModel.AlgorithmOption(FileShredderService.ShredAlgorithm.Enhanced7Pass, "Enhanced", "7 passes", 7).ToString(),
            new SystemInfoService.InfoEntry("Operating System", "Name", "Windows 11").ToString(),
            new SchedulableCategory(JunkType.TempFile, "Temporary Files").ToString(),
            new FileShredderViewModel.ShredFileItem { FileName = "report.docx" }.ToString(),
        ];

        Check(names[0] == $"Crash dump, {fmt}", $"Cleaner row is announced as its description and size ('{names[0]}')");
        Check(names[1] == @"C:\x.tmp", "A cleaner row without a description falls back to its path");
        Check(names[2] == "Crash Dumps, 0 items, 0 B", $"Cleaner group is announced with name, count and size ('{names[2]}')");
        Check(names[3] == "7-Zip, version 26.03" && names[4] == "9Remote", "Uninstaller rows are announced by program name (and version when known)");
        Check(names[5] == "Enhanced, 7 passes", "A shred algorithm option is announced by name and description");
        Check(names[6] == "Name: Windows 11", "A System Info row is announced as 'label: value'");
        Check(names[7] == "Temporary Files", "A scheduled-cleanup category is announced by its display name");
        Check(names[8] == "report.docx", "A shredder file row is announced by its file name");
        Check(System.Linq.Enumerable.All(names, n => !n.StartsWith("AuraClean.") && !n.Contains(" = ") && !n.Contains("{ ")), "No announced name is a CLR type name or a record dump");
    }

    private static async Task TestAnalyzeDoesNotBlockCallerThread()
    {
        // Real-GUI finding: the automatic dashboard scan started FileCleanerService.AnalyzeSystemJunkAsync
        // directly on the UI thread, and its synchronous file-system probing (drive enumeration,
        // Directory.Exists) froze the window ("Not Responding", blank) for 15-20 s at startup.
        // A stub scanner that blocks synchronously stands in for slow probing.
        int callerThread = Environment.CurrentManagedThreadId;
        int scannerThread = -1;
        var vm = new CleanerViewModel { IsAdvancedMode = false };
        vm.JunkScanner = (progress, ct, includeReviewOnly) =>
        {
            scannerThread = Environment.CurrentManagedThreadId;
            Thread.Sleep(1000);
            return Task.FromResult(new System.Collections.Generic.List<JunkItem>());
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var running = vm.AnalyzeCommand.ExecuteAsync(null);
        long returnedAfterMs = sw.ElapsedMilliseconds;

        Check(returnedAfterMs < 500, $"Starting an analysis returns control to the caller immediately ({returnedAfterMs} ms, scanner blocks for 1000 ms)");
        await running;
        Check(scannerThread != -1 && scannerThread != callerThread, "The scan itself runs on a worker thread, not the calling thread");
        Check(vm.HasCompletedAnalysis && !vm.IsBusy, "The analysis still completes normally afterwards");
    }

    private static void TestHonestPreScanStates()
    {
        var dupes = new DuplicateFinderViewModel();
        Check(dupes.EmptyStateTitle == "No scan yet", "Duplicate Finder says 'No scan yet' before scanning, not 'No duplicates found'");
        dupes.HasScanned = true;
        Check(dupes.EmptyStateTitle == "No duplicates found", "...and 'No duplicates found' only after a scan");

        var recovery = new FileRecoveryViewModel();
        Check(recovery.EmptyStateTitle == "No scan yet", "File Recovery says 'No scan yet' before scanning");
        recovery.HasScanned = true;
        Check(recovery.EmptyStateTitle == "Recycle Bin is empty", "...and reports an empty Recycle Bin only after a scan");

        var drive = new DriveOptimizeEntry();
        Check(drive.FragmentText == "—", "An unanalyzed drive shows '—', not '0%' fragmented");
        drive.FragmentPercent = 12;
        drive.IsAnalyzed = true;
        Check(drive.FragmentText == "12%", "An analyzed drive shows its measured fragmentation");

        var updater = new SoftwareUpdaterViewModel();
        Check(!updater.CanUpdate, "Update Selected is disabled before a check finds anything");
        updater.OutdatedCount = 2;
        Check(updater.CanUpdate, "...and enabled once outdated programs are found");
        updater.IsBusy = true;
        Check(!updater.CanUpdate, "...and disabled again while busy");
    }

    private static void TestDashboardWidgets()
    {
        const long GB = 1L << 30;

        // Storage breakdown: known parts, "Other files" fills the rest of used space, then "Free".
        var parts = MainViewModel.ComputeStorageBreakdown(total: 100 * GB, used: 60 * GB, programs: 20 * GB, junk: 5 * GB, recycleBin: 0);
        Check(string.Join(",", parts.Select(p => p.Name)) == "Programs,Cleanable junk,Other files,Free",
            "Empty slices (Recycle Bin = 0) are left out; Other files and Free always show");
        Check(parts.Single(p => p.Name == "Other files").Bytes == 35 * GB && parts.Single(p => p.Name == "Free").Bytes == 40 * GB,
            "Other files = used − known parts; Free = total − used");
        Check(parts.Sum(p => p.Bytes) == 100 * GB, "The slices add up to the drive size");

        var over = MainViewModel.ComputeStorageBreakdown(100 * GB, 10 * GB, programs: 30 * GB, junk: 10 * GB, recycleBin: 0);
        Check(over.Where(p => p.Name != "Free").Sum(p => p.Bytes) <= 10 * GB && over.All(p => p.Bytes >= 0),
            "Estimates larger than the used space are scaled down, never overflowing the bar");

        // Recommendations.
        var now = new DateTime(2026, 11, 28, 12, 0, 0);
        var healthy = new InsightInputs(0, now.AddDays(-1), "C:", 50, 200 * GB, 0, 40, 0, now.AddDays(-2), now);
        var good = MainViewModel.BuildInsights(healthy);
        Check(good.Count == 1 && good[0].Tone == "Ok" && !good[0].HasAction, "A healthy system gets a single 'all good' row with no action");

        var bad = MainViewModel.BuildInsights(healthy with
        {
            SevereThreats = 2, DriveFreePercent = 3, JunkBytes = 2 * GB, MemoryPercent = 92,
            LastThreatScan = null, HighImpactStartup = 4, LastCleaned = default,
        });
        Check(bad.Count == 5, $"At most five recommendations are shown ({bad.Count})");
        Check(bad[0].Tone == "Err" && bad[0].ViewName == "ThreatScanner" && bad[1].Tone == "Err" && bad[1].ViewName == "LargeFiles",
            "Threats come first, then a nearly full drive (critical below 5% free)");
        Check(bad.All(i => i.HasAction && MainViewModel.KnownViews.Contains(i.ViewName)), "Every actionable row opens a page that exists");
        Check(MainViewModel.BuildInsights(healthy with { LastThreatScan = now.AddDays(-10) }).Any(i => i.Title.Contains("10 days")),
            "A stale threat scan is reported with its age");
        Check(MainViewModel.BuildInsights(healthy with { SevereThreats = 1 })[0].Title == "1 serious threat found", "Singular wording for one threat");

        // Live samples and tones.
        var history = Array.Empty<double>();
        for (int i = 0; i < 70; i++)
            history = ResourceMetric.AppendSample(history, i, ResourceMetric.HistoryLength);
        Check(history.Length == 60 && history[0] == 10 && history[^1] == 69, "Sample history keeps the newest 60 values in order");
        Check(ResourceMetric.LoadToneKey(50, "AuraHueSky") == "AuraHueSky" && ResourceMetric.LoadToneKey(80, "AuraHueSky") == "AuraWarn"
              && ResourceMetric.LoadToneKey(95, "AuraHueSky") == "AuraErr" && ResourceMetric.LoadToneKey(double.NaN, "AuraHueSky") == "AuraHueSky",
            "Load colors: own hue when normal, warning from 75%, error from 90%, own hue when unavailable");
        Check(double.IsNaN(ResourceMonitor.ClampPercent(double.NaN)) && ResourceMonitor.ClampPercent(130) == 100 && ResourceMonitor.ClampPercent(-2) == 0,
            "Counter readings are clamped to 0–100 and unavailable stays unavailable");
        using (var monitor = new ResourceMonitor(Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\')))
        {
            Thread.Sleep(250);
            var s = monitor.Read();
            Check(!double.IsNaN(s.MemoryPercent) && s.MemoryTotalBytes > 0, $"Live memory reading works ({s.MemoryPercent:0}%)");
            Check(double.IsNaN(s.CpuPercent) || s.CpuPercent is >= 0 and <= 100, $"Live CPU reading is a percentage or unavailable ({s.CpuPercent:0.#})");
        }

        // Relative times.
        Check(MainViewModel.FormatAgo(now.AddSeconds(-20), now) == "Just now" && MainViewModel.FormatAgo(now.AddMinutes(-5), now) == "5 min ago"
              && MainViewModel.FormatAgo(now.AddHours(-3), now) == "3 h ago" && MainViewModel.FormatAgo(now.AddDays(-2), now) == "2 d ago"
              && MainViewModel.FormatAgo(now.AddSeconds(30), now) == "Just now",
            "Recent activity times read naturally (and a future stamp is 'Just now')");
    }

    private static void TestJunkTileStates()
    {
        Check(MainViewModel.FormatJunkTile(true, false, false, "") == "Scanning…", "While analyzing the tile says Scanning…, not 'Nothing to clean'");
        Check(MainViewModel.FormatJunkTile(false, false, false, "") == "Not scanned yet", "Never scanned / cancelled / failed analysis is 'Not scanned yet'");
        Check(MainViewModel.FormatJunkTile(false, false, true, "") == "Nothing to clean", "A completed analysis with zero results is 'Nothing to clean'");
        Check(MainViewModel.FormatJunkTile(false, true, true, "9.3 GB") == "9.3 GB", "Results show the reclaimable size");

        var vm = new CleanerViewModel();
        Check(!vm.HasCompletedAnalysis, "A fresh cleaner has not completed an analysis");
    }

    private static void TestQuickCleanPromptGate()
    {
        Check(SafetyPromptService.RequiresPrompt(showConfirmationDialogsSetting: false, alwaysAsk: true), "alwaysAsk prompts even when dialogs are disabled in settings");
        Check(!SafetyPromptService.RequiresPrompt(false, false), "Normal flows still honor the disabled-dialogs setting");
        Check(SafetyPromptService.RequiresPrompt(true, false), "Normal flows prompt when dialogs are enabled");
    }

    private static void TestPluralization()
    {
        Check(AuraClean.Helpers.FormatHelper.Pluralize(1, "item") == "1 item", "1 item is singular");
        Check(AuraClean.Helpers.FormatHelper.Pluralize(0, "item") == "0 items", "0 items is plural");
        Check(AuraClean.Helpers.FormatHelper.Pluralize(1234, "item") == 1234L.ToString("N0") + " items", "Large counts use the current culture's grouping and are plural");

        var cat = new JunkCategory { Name = "Test" };
        cat.Items.Add(new JunkItem { Path = @"C:\x", SizeBytes = 1 });
        Check(cat.ItemCountLabel == "1 item", "Category header reads '1 item', not '1 items'");
        cat.Items.Add(new JunkItem { Path = @"C:\y", SizeBytes = 1 });
        Check(cat.ItemCountLabel == "2 items", "Category header pluralizes at 2");
    }

    private static void Section(string name, Action test)
    {
        Console.WriteLine($"═══ QUALITY PASS: {name} ═══");
        try
        {
            test();
        }
        catch (Exception ex)
        {
            Check(false, $"Unexpected exception: {ex.GetType().Name}: {ex.Message}");
        }
        Console.WriteLine();
    }

    private static async Task SectionAsync(string name, Func<Task> test)
    {
        Console.WriteLine($"═══ QUALITY PASS: {name} ═══");
        try
        {
            await test();
        }
        catch (Exception ex)
        {
            Check(false, $"Unexpected exception: {ex.GetType().Name}: {ex.Message}");
        }
        Console.WriteLine();
    }

    private static void Check(bool condition, string message)
    {
        Console.ForegroundColor = condition ? ConsoleColor.Green : ConsoleColor.Red;
        Console.WriteLine($"  {(condition ? "PASS" : "FAIL")}: {message}");
        Console.ResetColor();
        if (condition) _pass++; else _fail++;
    }

    private static void TestMemoryDryRunHonesty()
    {
        var totalProcessCount = Process.GetProcesses().Length;

        var result = MemoryManagerService.BoostMemoryAsync(
            purgeStandbyList: true, dryRun: true).GetAwaiter().GetResult();

        Check(result.MemoryFreedBytes == 0,
            $"Dry run frees 0 bytes — no fabricated estimate (got {result.MemoryFreedBytes})");
        Check(!result.StandbyListPurged,
            "Dry run never claims the standby list was purged (it never calls into the real purge path)");
        Check(result.ProcessesTrimmed > 0,
            $"Dry run reports a nonzero eligible-process count ({result.ProcessesTrimmed})");
        Check(result.ProcessesTrimmed < totalProcessCount,
            $"Dry run's eligible count ({result.ProcessesTrimmed}) excludes protected processes, " +
            $"not the full process count ({totalProcessCount}) the old fabricated path claimed");
        Check(result.WorkingSetBefore == result.WorkingSetAfter,
            "Dry run leaves the reported working-set before/after identical (no simulated reduction)");
    }

    private static void TestRestorePointPolicyCheck()
    {
        // Ground-truthed live on this machine via `reg query` (read-only): no
        // HKLM\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore key exists here, so the
        // policy check must report "not disabled" rather than guessing from the old, undocumented
        // RPSessionInterval heuristic (which read 1, not 0, despite System Restore being actively
        // enabled and in use — 387 existing restore points on this machine).
        var disabledByPolicy = RestorePointService.IsSystemRestoreDisabledByPolicy();
        Check(!disabledByPolicy,
            "No Group Policy SystemRestore key present on this machine, so the check correctly reports 'not disabled'");
    }

    private static async Task TestAnalyzeCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            await FileCleanerService.AnalyzeSystemJunkAsync(ct: cts.Token);
            Check(false, "A pre-cancelled token should throw before returning");
        }
        catch (OperationCanceledException)
        {
            Check(true, "AnalyzeSystemJunkAsync honors a pre-cancelled token (CleanerViewModel.AnalyzeAsync now wires this through)");
        }
    }

    private static async Task TestBrowserScanCancellation()
    {
        var testDir = Path.Combine(Path.GetTempPath(), "AuraClean_BrowserScanCancel_Test");
        try
        {
            Directory.CreateDirectory(testDir);
            var fakeBrowser = new BrowserCleanerService.BrowserProfile("TestBrowser", testDir);

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                await BrowserCleanerService.ScanBrowserAsync(fakeBrowser, ct: cts.Token);
                Check(false, "A pre-cancelled token should throw before returning");
            }
            catch (OperationCanceledException)
            {
                Check(true, "ScanBrowserAsync honors a pre-cancelled token (BrowserCleanerViewModel.ScanBrowsersAsync now wires this through)");
            }
        }
        finally
        {
            try { if (Directory.Exists(testDir)) Directory.Delete(testDir, true); } catch { }
        }
    }

    private static async Task TestBrowserScanCancellationDuringDirectoryWalk()
    {
        // Regresses a PR #15 review finding: GetDirectorySize had no cancellation check at all,
        // so a token cancelled mid-scan (after the per-profile check, before the next one) was
        // silently ignored until the next profile directory — on a single-profile scan, that meant
        // cancellation never took effect. Cancelling from inside the progress callback fires after
        // the outer per-profile ct.ThrowIfCancellationRequested() but before the Cache directory is
        // measured, so only a cancellation check inside GetDirectorySize itself can catch it.
        var testDir = Path.Combine(Path.GetTempPath(), "AuraClean_BrowserScanCancel_MidWalk_Test");
        try
        {
            Directory.CreateDirectory(testDir);
            var cacheDir = Path.Combine(testDir, "Cache");
            Directory.CreateDirectory(cacheDir);
            for (int i = 0; i < 5; i++)
                File.WriteAllText(Path.Combine(cacheDir, $"entry{i}.tmp"), "x");

            var fakeBrowser = new BrowserCleanerService.BrowserProfile("TestBrowser", testDir);

            using var cts = new CancellationTokenSource();
            var progress = new Progress<string>(_ => cts.Cancel());

            try
            {
                await BrowserCleanerService.ScanBrowserAsync(fakeBrowser, progress: progress, ct: cts.Token);
                Check(false, "Cancelling during the directory-size walk should throw before the scan completes");
            }
            catch (OperationCanceledException)
            {
                Check(true, "GetDirectorySize now checks the token per-file, so cancellation mid-walk is honored " +
                    "instead of silently finishing the scan");
            }
        }
        finally
        {
            try { if (Directory.Exists(testDir)) Directory.Delete(testDir, true); } catch { }
        }
    }

    private static void TestMemoryResultLabelsFreezeAtCompletion()
    {
        // Regresses a PR #15 review finding: FreedLabel/TrimmedLabel were computed from the live
        // IsDryRun toggle, so flipping it after a result was displayed silently relabeled an
        // already-completed real boost as a preview (or vice versa). They must instead reflect the
        // mode captured at the moment that result was produced (ResultWasDryRun).
        var vm = new MemoryViewModel { IsDryRun = false };
        vm.ResultWasDryRun = vm.IsDryRun; // simulates what BoostMemoryAsync captures at completion
        vm.HasBoostResult = true;

        Check(vm.FreedLabel == "Memory Freed",
            $"A completed real boost shows the real-run label (got '{vm.FreedLabel}')");
        Check(vm.TrimmedLabel == "Processes trimmed",
            $"A completed real boost shows the real-run trimmed label (got '{vm.TrimmedLabel}')");

        vm.IsDryRun = true; // toggling the live switch afterward must not relabel the displayed result

        Check(vm.FreedLabel == "Memory Freed",
            $"Toggling Dry Run after completion must not relabel the already-displayed real result (got '{vm.FreedLabel}')");
        Check(vm.TrimmedLabel == "Processes trimmed",
            $"Toggling Dry Run after completion must not relabel the already-displayed trimmed count (got '{vm.TrimmedLabel}')");
    }

    private static async Task TestFileShredderCancellation()
    {
        // Regression for a Phase 2/3 UX gap: FileShredderViewModel.ShredAllAsync never created a
        // CancellationTokenSource and the view had no Cancel button, so a multi-pass destructive
        // overwrite could not be aborted once started — unlike every other long operation in the
        // app. The service itself already accepted a token; this proves it honors a pre-cancelled
        // one, the same mechanism the ViewModel's new Cancel button now triggers.
        var testDir = Path.Combine(Path.GetTempPath(), "AuraClean_ShredCancel_Test");
        try
        {
            Directory.CreateDirectory(testDir);
            var path = Path.Combine(testDir, "secret.bin");
            File.WriteAllBytes(path, new byte[64 * 1024]);

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                await FileShredderService.ShredFilesAsync(
                    [path], FileShredderService.ShredAlgorithm.Enhanced7Pass, progress: null, ct: cts.Token);
                Check(false, "A pre-cancelled token should throw before shredding anything");
            }
            catch (OperationCanceledException)
            {
                Check(true, "ShredFilesAsync honors a pre-cancelled token (FileShredderViewModel now wires this to a Cancel button)");
            }

            Check(File.Exists(path), "The file is untouched when shredding is cancelled before it starts");

            // Codex finding on PR #16: cancelling while the ONLY/last file is mid-overwrite used to be
            // swallowed by the per-file catch and reported as "1 failed" instead of cancellation.
            var bigPath = Path.Combine(testDir, "big.bin");
            File.WriteAllBytes(bigPath, new byte[32 * 1024 * 1024]);
            using var midCts = new CancellationTokenSource();
            var midProgress = new Progress<(int current, int total, string fileName)>(_ => midCts.CancelAfter(5));
            try
            {
                var midResult = await FileShredderService.ShredFilesAsync(
                    [bigPath], FileShredderService.ShredAlgorithm.Enhanced7Pass, midProgress, midCts.Token);
                Check(false, $"Cancelling mid-overwrite of the last file must throw, not return ({midResult.FilesFailed} failed)");
            }
            catch (OperationCanceledException)
            {
                Check(true, "Cancellation during the last file's overwrite propagates instead of being counted as a failure");
            }
        }
        finally
        {
            try { if (Directory.Exists(testDir)) Directory.Delete(testDir, true); } catch { }
        }
    }

    private static async Task TestUninstallerLeftoverScanCancellation()
    {
        // Regression for a Phase 2/3 UX gap: UninstallerViewModel had zero cancellation anywhere,
        // including its longest operation (the post-uninstall leftover scan across the registry
        // and file system), despite already having an IsScanning flag scoped correctly for it. The
        // service accepted a token already; this proves it honors a pre-cancelled one, the same
        // mechanism the ViewModel's new Cancel button now triggers via DeepScanAsync.
        var fakeProgram = new InstalledProgram
        {
            DisplayName = "AuraClean_NonExistent_Test_Program_XYZ",
            Publisher = "AuraClean Test Suite"
        };

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            await UninstallerService.PostUninstallScanAsync(fakeProgram, progress: null, ct: cts.Token);
            Check(false, "A pre-cancelled token should throw before scanning anything");
        }
        catch (OperationCanceledException)
        {
            Check(true, "PostUninstallScanAsync honors a pre-cancelled token (UninstallerViewModel now wires this to a Cancel button)");
        }
    }

    private static async Task TestForceDeleteServiceSafety()
    {
        // Regression for the Phase 2/3 feature gap named explicitly in the brief: ForceDeleteService
        // was only reachable internally via the Uninstaller's broken-uninstaller fallback, with no
        // UI path for the far more common case of a locked file in Large File Finder. Large File
        // Finder's new "Force Delete" button calls this same service method directly, so this
        // proves (a) its dry run is honest — it inspects without deleting or killing anything — and
        // (b) the protected-path safety gate that guards a normal delete still guards this one.
        var testDir = Path.Combine(Path.GetTempPath(), "AuraClean_ForceDelete_Test");
        try
        {
            Directory.CreateDirectory(testDir);
            var testFile = Path.Combine(testDir, "unlocked.txt");
            File.WriteAllText(testFile, "test content");

            var dryRunResult = await ForceDeleteService.ForceDeleteAsync(
                testFile, terminateLockers: true, scheduleBootDelete: true, dryRun: true);

            Check(dryRunResult.Success, "Dry run reports success (it only inspects, never fails)");
            Check(dryRunResult.ActionTaken == ForceDeleteService.ForceDeleteAction.DryRunOnly,
                $"Dry run takes no real action (got {dryRunResult.ActionTaken})");
            Check(File.Exists(testFile), "Dry run never actually deletes the file");
            Check(dryRunResult.KilledProcesses.Count == 0, "Dry run never terminates processes");

            var systemFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "kernel32.dll");
            var blockedResult = await ForceDeleteService.ForceDeleteAsync(
                systemFile, terminateLockers: true, scheduleBootDelete: true, dryRun: false);

            Check(!blockedResult.Success, "Force delete refuses a protected system file, exactly like a normal delete");
            Check(blockedResult.ActionTaken == ForceDeleteService.ForceDeleteAction.Failed,
                $"The refusal is reported as Failed, not silently ignored (got {blockedResult.ActionTaken})");
            Check(File.Exists(systemFile), "The protected system file is untouched");
        }
        finally
        {
            try { if (Directory.Exists(testDir)) Directory.Delete(testDir, true); } catch { }
        }
    }
}
