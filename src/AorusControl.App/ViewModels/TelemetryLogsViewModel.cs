using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.App.ViewModels;

/// <summary>
/// Pure view-state model for Page 04 (Telemetry &amp; Logs).
/// Zero synchronous disk/event-log/CSV work on the UI thread.
/// </summary>
public sealed class TelemetryLogsViewModel : ObservableObject
{
    private readonly Action _onToggleCsv;
    private readonly Action _onToggleGov;
    private readonly Action _onOpenFolder;
    private readonly Action<string> _onMarkWithTag;
    private readonly Action _onAnalyzeLastCsv;
    private readonly Action _onRefreshFolderStats;
    private readonly Action<int> _onPreviewAgeCleanup;
    private readonly Action<double> _onPreviewSizeCleanup;
    private readonly Action _onConfirmCleanup;
    private readonly Action _onCancelCleanup;
    private readonly Action _onRefreshForensics;
    private readonly Action _onAckForensics;

    // 04.1 Recorders & Companion Apps
    private bool _csvLogging;
    private string _csvStatusText = "Idle";
    private string _csvPathText = "--";
    private int _csvRowCount;
    private bool _govLogging;
    private string _govStatusText = "Idle";
    private string _govPathText = "--";
    private int _govEntryCount;
    private string _gccBadgeText = "CLOSED";
    private bool _gccRunning;
    private string _autoPlanBadgeText = "STOPPED";
    private bool _autoPlanRunning;
    private string _afterburnerBadgeText = "CLOSED";
    private bool _afterburnerRunning;

    // 04.2 Marks & Full-CSV Analysis
    private bool _hotkeyRegistered = true;
    private bool _hotkeyEnabled = true;
    private bool _isCapturingHotkey;
    private string _hotkeyDisplayLabel = "Ctrl+Shift+M";
    private string _hotkeyStatusText = "Ctrl+Shift+M: ACTIVE (works in fullscreen games)";
    private string _hotkeyButtonLabel = "Change Hotkey";
    private string _markTagInput = "event";
    private bool _isAnalyzingCsv;
    private string _analysisProgressText = "Ready (runs in background — never stalls heartbeat)";
    private bool _hasAnalysisResult;
    private bool _analysisHasCutoff;
    private string _analysisBadgeText = "NO SCAN YET";
    private string _analysisSummaryText = "Click Analyze Last CSV to run full-CSV guard_state==Cutoff scan in background.";

    // 04.3 Log Hygiene (Opt-In Only)
    private string _folderSizeText = "-- MB";
    private string _folderBreakdownText = "Click Refresh Folder to scan logs.";
    private string _keepDaysInput = "14";
    private string _maxSizeMbInput = "100";
    private bool _hasPendingCleanup;
    private string _pendingCleanupSummary = string.Empty;
    private string _cleanupDeleteModeText = "Deletion mode: Moves files to Windows Recycle Bin (recoverable). Active logs, markers & watchdog files excluded.";
    private string _cleanupStatusText = "Opt-in only — moves confirmed files to Windows Recycle Bin.";

    // 04.4 Crash Forensics (Works Without Admin)
    private bool _isAdmin;
    private bool _isScanningForensics;
    private bool _forensicsAlertDetected;
    private string _forensicsHeadline = "Scanning in background...";
    private string _eventLogStatusNote = "Pending background query...";
    private bool _eventLogReadable = true;
    private string _staleWatchdogSummary = "0 stale watchdog files";
    private bool _hasNonAdminLimitations;
    private long? _lastKp41RecordId;

    public ObservableCollection<string> RecentMarks { get; } = [];
    public ObservableCollection<string> AnalysisResultLines { get; } = [];
    public ObservableCollection<string> PendingCleanupFiles { get; } = [];
    public ObservableCollection<string> LastCsvRows { get; } = [];
    public ObservableCollection<string> NonAdminLimitations { get; } = [];
    public ObservableCollection<string> StaleWatchdogFiles { get; } = [];

    public bool CsvLogging { get => _csvLogging; set { if (SetProperty(ref _csvLogging, value)) OnPropertyChanged(nameof(CsvButtonText)); } }
    public string CsvButtonText => CsvLogging ? "Stop CSV Log" : "Start CSV Log";
    public string CsvStatusText { get => _csvStatusText; set => SetProperty(ref _csvStatusText, value); }
    public string CsvPathText { get => _csvPathText; set => SetProperty(ref _csvPathText, value); }
    public int CsvRowCount { get => _csvRowCount; set => SetProperty(ref _csvRowCount, value); }

    public bool GovLogging { get => _govLogging; set { if (SetProperty(ref _govLogging, value)) OnPropertyChanged(nameof(GovButtonText)); } }
    public string GovButtonText => GovLogging ? "Stop Gov Log" : "Start Gov Log";
    public string GovStatusText { get => _govStatusText; set => SetProperty(ref _govStatusText, value); }
    public string GovPathText { get => _govPathText; set => SetProperty(ref _govPathText, value); }
    public int GovEntryCount { get => _govEntryCount; set => SetProperty(ref _govEntryCount, value); }

    public string GccBadgeText { get => _gccBadgeText; set => SetProperty(ref _gccBadgeText, value); }
    public bool GccRunning { get => _gccRunning; set => SetProperty(ref _gccRunning, value); }
    public string AutoPlanBadgeText { get => _autoPlanBadgeText; set => SetProperty(ref _autoPlanBadgeText, value); }
    public bool AutoPlanRunning { get => _autoPlanRunning; set => SetProperty(ref _autoPlanRunning, value); }
    public string AfterburnerBadgeText { get => _afterburnerBadgeText; set => SetProperty(ref _afterburnerBadgeText, value); }
    public bool AfterburnerRunning { get => _afterburnerRunning; set => SetProperty(ref _afterburnerRunning, value); }

    public bool HotkeyRegistered { get => _hotkeyRegistered; set => SetProperty(ref _hotkeyRegistered, value); }
    public bool HotkeyEnabled { get => _hotkeyEnabled; set => SetProperty(ref _hotkeyEnabled, value); }
    public bool IsCapturingHotkey
    {
        get => _isCapturingHotkey;
        set
        {
            if (SetProperty(ref _isCapturingHotkey, value))
                HotkeyButtonLabel = value ? "Press shortcut..." : "Change Hotkey";
        }
    }
    public string HotkeyDisplayLabel { get => _hotkeyDisplayLabel; set => SetProperty(ref _hotkeyDisplayLabel, value); }
    public string HotkeyButtonLabel { get => _hotkeyButtonLabel; set => SetProperty(ref _hotkeyButtonLabel, value); }
    public string HotkeyStatusText { get => _hotkeyStatusText; set => SetProperty(ref _hotkeyStatusText, value); }
    public string MarkTagInput { get => _markTagInput; set => SetProperty(ref _markTagInput, value); }

    public bool IsAnalyzingCsv { get => _isAnalyzingCsv; set => SetProperty(ref _isAnalyzingCsv, value); }
    public string AnalysisProgressText { get => _analysisProgressText; set => SetProperty(ref _analysisProgressText, value); }
    public bool HasAnalysisResult { get => _hasAnalysisResult; set => SetProperty(ref _hasAnalysisResult, value); }
    public bool AnalysisHasCutoff { get => _analysisHasCutoff; set => SetProperty(ref _analysisHasCutoff, value); }
    public string AnalysisBadgeText { get => _analysisBadgeText; set => SetProperty(ref _analysisBadgeText, value); }
    public string AnalysisSummaryText { get => _analysisSummaryText; set => SetProperty(ref _analysisSummaryText, value); }

    public string FolderSizeText { get => _folderSizeText; set => SetProperty(ref _folderSizeText, value); }
    public string FolderBreakdownText { get => _folderBreakdownText; set => SetProperty(ref _folderBreakdownText, value); }
    public string KeepDaysInput { get => _keepDaysInput; set => SetProperty(ref _keepDaysInput, value); }
    public string MaxSizeMbInput { get => _maxSizeMbInput; set => SetProperty(ref _maxSizeMbInput, value); }
    public bool HasPendingCleanup { get => _hasPendingCleanup; set => SetProperty(ref _hasPendingCleanup, value); }
    public string PendingCleanupSummary { get => _pendingCleanupSummary; set => SetProperty(ref _pendingCleanupSummary, value); }
    public string CleanupDeleteModeText { get => _cleanupDeleteModeText; set => SetProperty(ref _cleanupDeleteModeText, value); }
    public string CleanupStatusText { get => _cleanupStatusText; set => SetProperty(ref _cleanupStatusText, value); }

    public bool IsAdmin { get => _isAdmin; set => SetProperty(ref _isAdmin, value); }
    public bool IsScanningForensics { get => _isScanningForensics; set => SetProperty(ref _isScanningForensics, value); }
    public bool ForensicsAlertDetected { get => _forensicsAlertDetected; set => SetProperty(ref _forensicsAlertDetected, value); }
    public string ForensicsHeadline { get => _forensicsHeadline; set => SetProperty(ref _forensicsHeadline, value); }
    public string EventLogStatusNote { get => _eventLogStatusNote; set => SetProperty(ref _eventLogStatusNote, value); }
    public bool EventLogReadable { get => _eventLogReadable; set => SetProperty(ref _eventLogReadable, value); }
    public string StaleWatchdogSummary { get => _staleWatchdogSummary; set => SetProperty(ref _staleWatchdogSummary, value); }
    public bool HasNonAdminLimitations { get => _hasNonAdminLimitations; set => SetProperty(ref _hasNonAdminLimitations, value); }
    public long? LastKp41RecordId => _lastKp41RecordId;

    public ICommand ToggleCsvCommand { get; }
    public ICommand ToggleGovCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand MarkEventWithTagCommand { get; }
    public ICommand AnalyzeLastCsvCommand { get; }
    public ICommand RefreshFolderStatsCommand { get; }
    public ICommand PreviewAgeCleanupCommand { get; }
    public ICommand PreviewSizeCleanupCommand { get; }
    public ICommand ConfirmCleanupCommand { get; }
    public ICommand CancelCleanupCommand { get; }
    public ICommand RefreshForensicsCommand { get; }
    public ICommand AckForensicsCommand { get; }

    public TelemetryLogsViewModel(
        Action onToggleCsv,
        Action onToggleGov,
        Action onOpenFolder,
        Action<string> onMarkWithTag,
        Action onAnalyzeLastCsv,
        Action onRefreshFolderStats,
        Action<int> onPreviewAgeCleanup,
        Action<double> onPreviewSizeCleanup,
        Action onConfirmCleanup,
        Action onCancelCleanup,
        Action onRefreshForensics,
        Action onAckForensics)
    {
        _onToggleCsv = onToggleCsv;
        _onToggleGov = onToggleGov;
        _onOpenFolder = onOpenFolder;
        _onMarkWithTag = onMarkWithTag;
        _onAnalyzeLastCsv = onAnalyzeLastCsv;
        _onRefreshFolderStats = onRefreshFolderStats;
        _onPreviewAgeCleanup = onPreviewAgeCleanup;
        _onPreviewSizeCleanup = onPreviewSizeCleanup;
        _onConfirmCleanup = onConfirmCleanup;
        _onCancelCleanup = onCancelCleanup;
        _onRefreshForensics = onRefreshForensics;
        _onAckForensics = onAckForensics;

        ToggleCsvCommand = new RelayCommand(_onToggleCsv);
        ToggleGovCommand = new RelayCommand(_onToggleGov);
        OpenFolderCommand = new RelayCommand(_onOpenFolder);
        MarkEventWithTagCommand = new RelayCommand(() => _onMarkWithTag(MarkTagInput));
        AnalyzeLastCsvCommand = new RelayCommand(_onAnalyzeLastCsv);
        RefreshFolderStatsCommand = new RelayCommand(_onRefreshFolderStats);
        PreviewAgeCleanupCommand = new RelayCommand(() =>
        {
            if (int.TryParse(KeepDaysInput, out int days)) _onPreviewAgeCleanup(days);
            else CleanupStatusText = "Enter a valid whole number of days.";
        });
        PreviewSizeCleanupCommand = new RelayCommand(() =>
        {
            if (double.TryParse(MaxSizeMbInput, out double mb)) _onPreviewSizeCleanup(mb);
            else CleanupStatusText = "Enter a valid size cap in MB.";
        });
        ConfirmCleanupCommand = new RelayCommand(_onConfirmCleanup);
        CancelCleanupCommand = new RelayCommand(_onCancelCleanup);
        RefreshForensicsCommand = new RelayCommand(_onRefreshForensics);
        AckForensicsCommand = new RelayCommand(_onAckForensics);
    }

    public void UpdateLiveStatus(
        bool isAdmin,
        bool csvLogging, string? csvPath, int csvRows,
        bool govLogging, string? govPath, int govEntries,
        CompanionAppsStatus? apps,
        bool hotkeyRegistered, int hotkeyErrorCode,
        IReadOnlyList<string> recentMarks,
        string? hotkeyDisplayLabel = null,
        string? hotkeyStatusMessage = null,
        bool hotkeyEnabled = true)
    {
        IsAdmin = isAdmin;
        CsvLogging = csvLogging;
        CsvRowCount = csvRows;
        CsvStatusText = csvLogging ? $"REC ({csvRows} rows)" : "IDLE";
        CsvPathText = !string.IsNullOrWhiteSpace(csvPath) ? Path.GetFileName(csvPath) : "--";

        GovLogging = govLogging;
        GovEntryCount = govEntries;
        GovStatusText = govLogging ? $"REC ({govEntries} entries)" : "IDLE";
        GovPathText = !string.IsNullOrWhiteSpace(govPath) ? Path.GetFileName(govPath) : "--";

        GccRunning = apps?.GccRunning == true;
        GccBadgeText = GccRunning ? "RUNNING" : "CLOSED";
        AutoPlanRunning = apps?.AutoPowerPlanRunning == true;
        AutoPlanBadgeText = AutoPlanRunning ? "RUNNING" : "STOPPED";
        AfterburnerRunning = apps?.AfterburnerRunning == true;
        AfterburnerBadgeText = AfterburnerRunning ? "RUNNING" : "CLOSED";

        HotkeyRegistered = hotkeyRegistered;
        HotkeyEnabled = hotkeyEnabled;
        HotkeyDisplayLabel = !string.IsNullOrWhiteSpace(hotkeyDisplayLabel) ? hotkeyDisplayLabel : "Ctrl+Shift+M";
        if (!string.IsNullOrWhiteSpace(hotkeyStatusMessage))
        {
            HotkeyStatusText = hotkeyStatusMessage;
        }
        else if (!hotkeyEnabled)
        {
            HotkeyStatusText = "Global hotkey disabled (use the on-page Mark Event button).";
        }
        else
        {
            HotkeyStatusText = Win32HotkeyErrorDecoder.FormatFailure(HotkeyDisplayLabel, hotkeyRegistered ? 0 : hotkeyErrorCode);
        }

        RecentMarks.Clear();
        foreach (string m in recentMarks) RecentMarks.Add(m);
    }

    public void ApplyFolderStats(LogFolderStats stats)
    {
        FolderSizeText = $"{stats.TotalMegabytes:F2} MB ({stats.TotalFileCount} files)";
        string span = stats.OldestFileLocal.HasValue && stats.NewestFileLocal.HasValue
            ? $"{stats.OldestFileLocal:yyyy-MM-dd} → {stats.NewestFileLocal:yyyy-MM-dd}"
            : "empty";
        FolderBreakdownText = $"CSV: {stats.TelemetryCsvCount} · Gov: {stats.GovLogCount} · Summary: {stats.SummaryCount} · Watchdog (protected): {stats.WatchdogArtifactCount} · {span}";
    }

    public void ApplyPendingCleanupPlan(LogCleanupPlan? plan)
    {
        PendingCleanupFiles.Clear();
        if (plan == null || plan.Candidates.Count == 0)
        {
            HasPendingCleanup = false;
            PendingCleanupSummary = string.Empty;
            if (plan != null) CleanupStatusText = $"Nothing eligible for cleanup ({plan.ModeDescription}).";
            return;
        }

        foreach (LogCleanupCandidate cand in plan.Candidates)
            PendingCleanupFiles.Add(cand.DisplayLine);

        string dest = plan.DeleteMode == LogDeleteMode.RecycleBin ? "Windows Recycle Bin (recoverable)" : "PERMANENT delete";
        HasPendingCleanup = true;
        PendingCleanupSummary = $"Move {plan.Candidates.Count} archived file(s) ({plan.TotalMegabytesToFree:F2} MB) to {dest} — {plan.ModeDescription}.";
        CleanupDeleteModeText = plan.DeleteMode == LogDeleteMode.RecycleBin
            ? "Deletion mode: Windows Recycle Bin (recoverable). Active logs, markers & watchdog files excluded."
            : "Deletion mode: PERMANENT. Active logs, markers & watchdog files excluded.";
        CleanupStatusText = "Awaiting explicit confirmation (no files removed yet).";
    }

    public void ApplyAnalysisResult(
        SessionSummaryReport? report,
        FullCsvGuardCutoffScanResult? scan,
        string? error,
        long? elapsedMs = null,
        double? peakWsMb = null,
        double? deltaWsMb = null,
        double? uiDispatchMs = null)
    {
        IsAnalyzingCsv = false;
        AnalysisResultLines.Clear();
        if (!string.IsNullOrWhiteSpace(error))
        {
            HasAnalysisResult = false;
            AnalysisBadgeText = "ERROR";
            AnalysisProgressText = error;
            AnalysisSummaryText = error;
            AnalysisResultLines.Add(error);
            return;
        }

        if (scan == null || report == null) return;
        HasAnalysisResult = true;
        AnalysisHasCutoff = scan.HasCutoff;
        AnalysisBadgeText = scan.HasCutoff
            ? $"{scan.CutoffRowCount} CUTOFF ROW(S) FOUND"
            : "0 CUTOFFS (CLEAN)";

        string timingNote = elapsedMs.HasValue
            ? $" ({elapsedMs.Value} ms bg" +
              (peakWsMb.HasValue ? $", peak WS {peakWsMb.Value:F1} MB / +{Math.Max(0, deltaWsMb ?? 0):F1} MB" : "") +
              (uiDispatchMs.HasValue ? $", UI {uiDispatchMs.Value:F1} ms" : "") + ")"
            : "";
        AnalysisProgressText = $"Scanned {scan.TotalRows:N0} rows of {Path.GetFileName(scan.CsvPath)} in background{timingNote}.";

        string cutLine = scan.HasCutoff
            ? $"First cutoff: {scan.FirstCutoffLocal:HH:mm:ss} — {scan.FirstCutoffMessage}"
            : "Full-CSV guard_state==Cutoff scan: 0 rows across all phases & gaps.";
        string statsLine = $"CPU EC Avg/Peak: {FmtD(report.EcCpuTempC.Avg)}/{FmtD(report.EcCpuTempC.Max)}°C · GPU Avg/Peak: {FmtD(report.GpuTempC.Avg)}/{FmtD(report.GpuTempC.Max)}°C · Hotspot Peak: {FmtD(report.GpuHotspotTempC.Max)}°C";
        string govLine = $"Gov Replay: Warn={report.WouldWarnCount}, Clamp={report.WouldClampCount} (Mod={report.WouldModerateClampCount}/Hard={report.WouldHardClampCount}), Fault={report.SensorFaultCount}";

        AnalysisSummaryText = $"{cutLine}\n{statsLine}\n{govLine}";
        AnalysisResultLines.Add(cutLine);
        AnalysisResultLines.Add(statsLine);
        AnalysisResultLines.Add(govLine);

        foreach (EventMarkEntry m in report.Marks)
            AnalysisResultLines.Add($"[MARK {m.TimestampLocal:HH:mm:ss}] {m.Tag} (CPU {FmtD(m.CpuC)}°C / GPU {FmtD(m.GpuC)}°C)");
        foreach (GovernorTriggerEvent t in report.Triggers)
            AnalysisResultLines.Add($"[GOV {t.TimestampLocal:HH:mm:ss}] {t.StateTransition} ({t.Action}, {t.PredictorTiming})");
    }

    public void ApplyForensics(ForensicsSnapshot snap)
    {
        IsScanningForensics = false;
        _lastKp41RecordId = snap.Kp41RecordId;
        ForensicsAlertDetected = snap.UncleanShutdownDetected;
        ForensicsHeadline = snap.Headline;
        EventLogReadable = snap.EventLogReadable;
        EventLogStatusNote = snap.EventLogStatusNote;
        StaleWatchdogSummary = snap.StaleWatchdogCount == 0
            ? "0 stale watchdog state files"
            : $"{snap.StaleWatchdogCount} stale unrecovered watchdog file(s)";

        StaleWatchdogFiles.Clear();
        foreach (string f in snap.StaleWatchdogFiles) StaleWatchdogFiles.Add(f);

        LastCsvRows.Clear();
        foreach (string r in snap.LastRowSummaries) LastCsvRows.Add(r);

        NonAdminLimitations.Clear();
        foreach (string lim in snap.NonAdminLimitations) NonAdminLimitations.Add(lim);
        HasNonAdminLimitations = NonAdminLimitations.Count > 0;
    }

    private static string FmtD(double? v) => v.HasValue ? $"{v.Value:F1}" : "--";
}
