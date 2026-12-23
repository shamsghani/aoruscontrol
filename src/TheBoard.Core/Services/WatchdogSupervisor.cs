using System.Diagnostics;

namespace TheBoard.Core.Services;

public interface IWatchdogProcessController
{
    bool Start(string watchdogExePath, int parentPid, string statePath, string heartbeatPath, int timeoutMs, out string? error);
    bool IsAlive { get; }
    int? ProcessId => null;
    void StopCleanly();
    void TouchHeartbeat(string heartbeatPath, DateTime utcNow);
}

public sealed class LiveWatchdogProcessController : IWatchdogProcessController
{
    private Process? _proc;

    public bool IsAlive
    {
        get
        {
            if (_proc == null) return false;
            try { return !_proc.HasExited; }
            catch { return false; }
        }
    }

    public int? ProcessId
    {
        get
        {
            if (_proc == null) return null;
            try { return _proc.Id; }
            catch { return null; }
        }
    }

    public bool Start(string watchdogExePath, int parentPid, string statePath, string heartbeatPath, int timeoutMs, out string? error)
    {
        error = null;
        if (!File.Exists(watchdogExePath))
        {
            error = $"Watchdog executable not found: {watchdogExePath}";
            return false;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = watchdogExePath,
                Arguments = $"--parent-pid {parentPid} --state \"{statePath}\" --heartbeat \"{heartbeatPath}\" --timeout-ms {timeoutMs}",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            _proc = Process.Start(psi);
            if (_proc == null)
            {
                error = "Process.Start returned null for theboard-failsafe.exe";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public void StopCleanly()
    {
        if (_proc == null) return;
        try
        {
            if (!_proc.HasExited)
            {
                if (!_proc.WaitForExit(2000))
                    _proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // best-effort stop
        }
        finally
        {
            _proc.Dispose();
            _proc = null;
        }
    }

    public void TouchHeartbeat(string heartbeatPath, DateTime utcNow) =>
        WatchdogProtocol.TouchHeartbeat(heartbeatPath, utcNow);
}

/// <summary>
/// Unified Stage 6c-3 watchdog supervisor. Keeps theboard-failsafe.exe live whenever ANY
/// hardware override is active (even with Governor Actions disarmed), gates heartbeats
/// on recent control-loop completion (15 s stall window), detects unexpected exit, and
/// performs clean state/file teardown when no overrides remain.
/// </summary>
public sealed class WatchdogSupervisor
{
    private readonly IWatchdogProcessController _processController;
    private readonly string _statePath;
    private readonly string _heartbeatPath;
    private readonly string _watchdogExePath;
    private readonly int _parentPid;
    private readonly DateTime _parentStartTimeUtc;
    private readonly int _timeoutMs;
    private readonly double _maxLoopStallSec;

    private bool _active;
    private long _lastLoopCompletedUtcTicks;

    public string StatePath => _statePath;
    public string HeartbeatPath => _heartbeatPath;
    public WatchdogState CurrentState { get; private set; }
    public bool IsRunning => _active && _processController.IsAlive;
    public int? ProcessId => _active ? _processController.ProcessId : null;

    public WatchdogSupervisor(
        IWatchdogProcessController processController,
        string statePath,
        string heartbeatPath,
        string watchdogExePath,
        int parentPid,
        DateTime parentStartTimeUtc,
        int timeoutMs = 30000,
        double maxLoopStallSec = 15.0)
    {
        _processController = processController ?? throw new ArgumentNullException(nameof(processController));
        _statePath = statePath ?? throw new ArgumentNullException(nameof(statePath));
        _heartbeatPath = heartbeatPath ?? throw new ArgumentNullException(nameof(heartbeatPath));
        _watchdogExePath = watchdogExePath ?? throw new ArgumentNullException(nameof(watchdogExePath));
        _parentPid = parentPid;
        _parentStartTimeUtc = parentStartTimeUtc;
        _timeoutMs = timeoutMs;
        _maxLoopStallSec = maxLoopStallSec;
        CurrentState = new WatchdogState
        {
            ParentPid = parentPid,
            ParentStartTimeUtc = parentStartTimeUtc,
            CreatedUtc = DateTime.UtcNow
        };
    }

    public bool EnsureRunningForOverrides(
        bool needsWatchdog,
        WatchdogOwnershipSnapshot ownership,
        string? originalPowerPlanGuid,
        string? pausedAutoPowerPlanPath,
        DateTime nowUtc,
        out string? error)
    {
        error = null;
        if (!needsWatchdog)
        {
            if (_active)
                StopCleanly();
            return true;
        }

        WatchdogState updated = BuildState(CurrentState, ownership, originalPowerPlanGuid, pausedAutoPowerPlanPath, nowUtc, cleanExit: false);
        CurrentState = updated;
        WatchdogProtocol.SaveState(_statePath, updated);

        if (_active)
            return true;

        Interlocked.Exchange(ref _lastLoopCompletedUtcTicks, nowUtc.Ticks);
        _processController.TouchHeartbeat(_heartbeatPath, nowUtc);
        if (!_processController.Start(_watchdogExePath, _parentPid, _statePath, _heartbeatPath, _timeoutMs, out error))
        {
            _active = false;
            return false;
        }

        _active = true;
        return true;
    }

    public void UpdateOwnership(WatchdogOwnershipSnapshot ownership)
    {
        if (!_active)
            return;

        CurrentState = BuildState(CurrentState, ownership, CurrentState.OriginalPowerPlanGuid, CurrentState.PausedAutoPowerPlanPath, CurrentState.CreatedUtc, cleanExit: false);
        WatchdogProtocol.SaveState(_statePath, CurrentState);
    }

    public void ClearPausedAutoPowerPlanPath()
    {
        if (!_active)
            return;

        CurrentState = CurrentState with { PausedAutoPowerPlanPath = null };
        WatchdogProtocol.SaveState(_statePath, CurrentState);
    }

    public void RecordLoopCompleted(DateTime utcNow)
    {
        Interlocked.Exchange(ref _lastLoopCompletedUtcTicks, utcNow.Ticks);
    }

    public bool TryPulseHeartbeat(DateTime utcNow)
    {
        if (!_active)
            return false;

        long lastTicks = Interlocked.Read(ref _lastLoopCompletedUtcTicks);
        if (!WatchdogProtocol.IsLoopFreshForHeartbeat(lastTicks, utcNow, _maxLoopStallSec))
            return false;

        _processController.TouchHeartbeat(_heartbeatPath, utcNow);
        return true;
    }

    public bool CheckUnexpectedDeath()
    {
        if (!_active)
            return false;

        if (!_processController.IsAlive)
        {
            _active = false;
            return true;
        }

        return false;
    }

    public void StopCleanly()
    {
        if (!_active)
            return;

        _active = false;
        CurrentState = CurrentState with { CleanExit = true };
        try { WatchdogProtocol.SaveState(_statePath, CurrentState); } catch { /* best-effort */ }
        _processController.StopCleanly();
        WatchdogProtocol.CleanupWatchdogFiles(_statePath, _heartbeatPath);
    }

    private WatchdogState BuildState(
        WatchdogState existing,
        WatchdogOwnershipSnapshot own,
        string? origPlanGuid,
        string? pausedAutoPlanPath,
        DateTime createdUtc,
        bool cleanExit)
    {
        return existing with
        {
            ParentPid = _parentPid,
            ParentStartTimeUtc = _parentStartTimeUtc,
            CreatedUtc = createdUtc,
            CleanExit = cleanExit,
            BaselineFixedFanStatus = own.BaselineFixedFanStatus,
            BaselineAutoFanStatus = own.BaselineAutoFanStatus,
            BaselineStepFanStatus = own.BaselineStepFanStatus,
            BaselineNvThermalTarget = own.BaselineNvThermalTarget,
            BaselineDynamicBoostStatus = own.BaselineDynamicBoostStatus,
            FixedFanOverrideOwned = own.FixedFanOverrideOwned,
            AutoFanOverrideOwned = own.AutoFanOverrideOwned,
            StepFanOverrideOwned = own.StepFanOverrideOwned,
            NvThermalTargetOverrideOwned = own.NvThermalTargetOverrideOwned,
            DynamicBoostOverrideOwned = own.DynamicBoostOverrideOwned,
            GpuClocksLocked = own.GpuClocksLocked,
            OriginalPowerPlanGuid = origPlanGuid,
            PausedAutoPowerPlanPath = pausedAutoPlanPath,
            ManagedPlanGuid = own.ManagedPlanGuid,
            CpuClampActive = own.CpuClampActive,
            NormalAcCaps = own.NormalAcCaps ?? existing.NormalAcCaps,
            NormalDcCaps = own.NormalDcCaps ?? existing.NormalDcCaps
        };
    }
}
