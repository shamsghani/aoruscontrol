using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace AorusControl.Core.Services;

public sealed record CompanionAppsStatus(
    bool GccRunning,
    bool AutoPowerPlanRunning,
    bool AfterburnerRunning)
{
    public string FormatSummary() =>
        $"GCC={(GccRunning ? 1 : 0)};AutoPowerPlan={(AutoPowerPlanRunning ? 1 : 0)};Afterburner={(AfterburnerRunning ? 1 : 0)}";

    public static CompanionAppsStatus? ParseSummary(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
            return null;

        bool? gcc = null;
        bool? app = null;
        bool? ab = null;

        foreach (string part in summary.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || eq >= part.Length - 1) continue;
            string key = part[..eq].Trim();
            string val = part[(eq + 1)..].Trim();
            bool? flag = val == "1" ? true : (val == "0" ? false : null);
            if (!flag.HasValue) continue;

            if (key.Equals("GCC", StringComparison.OrdinalIgnoreCase)) gcc = flag;
            else if (key.Equals("AutoPowerPlan", StringComparison.OrdinalIgnoreCase)) app = flag;
            else if (key.Equals("Afterburner", StringComparison.OrdinalIgnoreCase)) ab = flag;
        }

        if (!gcc.HasValue && !app.HasValue && !ab.HasValue)
            return null;

        return new CompanionAppsStatus(gcc ?? false, app ?? false, ab ?? false);
    }
}

/// <summary>
/// Read-only detector for companion tools (Gigabyte Control Center, AutoPowerPlan, MSI Afterburner)
/// using exact process name matching so unrelated services like OneApp.IGCC.WinService never false-match.
/// </summary>
public sealed class CompanionProcessDetector
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(5);

    private readonly object _sync = new();
    private DateTime _lastPollUtc = DateTime.MinValue;
    private CompanionAppsStatus _cached = new(false, false, false);

    public CompanionAppsStatus GetSnapshot(DateTime? nowUtc = null)
    {
        DateTime now = nowUtc ?? DateTime.UtcNow;
        lock (_sync)
        {
            if ((now - _lastPollUtc) < CacheTtl)
                return _cached;

            _lastPollUtc = now;
            try
            {
                Process[] procs = Process.GetProcesses();
                var names = new List<string>(procs.Length);
                foreach (Process p in procs)
                {
                    try
                    {
                        names.Add(p.ProcessName);
                    }
                    catch
                    {
                        // ignore exited or restricted processes
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
                _cached = DetectFromProcessNames(names);
            }
            catch
            {
                // keep last known snapshot on transient enumeration failure
            }

            return _cached;
        }
    }

    public static CompanionAppsStatus DetectFromProcessNames(IEnumerable<string> processNames)
    {
        bool gcc = false;
        bool autoPowerPlan = false;
        bool afterburner = false;

        foreach (string rawName in processNames)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                continue;

            string name = rawName.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name[..^4];

            // Exact match so Intel's OneApp.IGCC.WinService never false-matches "GCC"
            if (name.Equals("GCC", StringComparison.OrdinalIgnoreCase)
                || name.Equals("GigabyteControlCenter", StringComparison.OrdinalIgnoreCase)
                || name.Equals("GbtControlCenter", StringComparison.OrdinalIgnoreCase))
            {
                gcc = true;
            }
            else if (name.Equals("AutoPowerPlan", StringComparison.OrdinalIgnoreCase))
            {
                autoPowerPlan = true;
            }
            else if (name.Equals("MSIAfterburner", StringComparison.OrdinalIgnoreCase))
            {
                afterburner = true;
            }
        }

        return new CompanionAppsStatus(gcc, autoPowerPlan, afterburner);
    }

    public static bool StopAutoPowerPlan(out string? exePath, out string message)
    {
        exePath = null;
        string fallbackPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AutoPowerPlan",
            "AutoPowerPlan.exe");

        Process[] procs = Process.GetProcessesByName("AutoPowerPlan");
        if (procs.Length == 0)
        {
            message = "AutoPowerPlan.exe is not running.";
            return false;
        }

        int killedCount = 0;
        var errors = new List<string>();
        foreach (Process p in procs)
        {
            try
            {
                try
                {
                    if (exePath == null && p.MainModule?.FileName is { Length: > 0 } modPath)
                        exePath = modPath;
                }
                catch
                {
                    // ignore module query error
                }

                try
                {
                    if (p.CloseMainWindow())
                        p.WaitForExit(300);
                }
                catch
                {
                    // ignore graceful close failure
                }

                if (!p.HasExited)
                {
                    p.Kill();
                    p.WaitForExit(1500);
                }

                if (p.HasExited)
                    killedCount++;
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
            }
            finally
            {
                p.Dispose();
            }
        }

        exePath ??= File.Exists(fallbackPath) ? fallbackPath : null;
        bool stillRunning = Process.GetProcessesByName("AutoPowerPlan").Any(p => { p.Dispose(); return true; });

        if (!stillRunning)
        {
            message = $"Paused AutoPowerPlan.exe ({killedCount} process(es) stopped; path={exePath ?? "unknown"}).";
            return true;
        }

        message = $"AutoPowerPlan.exe still running after stop attempt ({string.Join("; ", errors)}).";
        return false;
    }

    public static bool TryRelaunchAutoPowerPlan(string? exePath, out string message)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            message = $"Cannot relaunch AutoPowerPlan.exe: path '{exePath ?? "--"}' not found.";
            return false;
        }

        Process[] existing = Process.GetProcessesByName("AutoPowerPlan");
        foreach (Process p in existing) p.Dispose();
        if (existing.Length > 0)
        {
            message = "AutoPowerPlan.exe is already running.";
            return true;
        }

        string workDir = Path.GetDirectoryName(exePath) ?? string.Empty;

        if (IsCurrentProcessElevated())
        {
            if (TryLaunchDeElevatedViaShellToken(exePath, workDir, out int pid, out string shellErr))
            {
                message = $"Relaunched AutoPowerPlan.exe (PID={pid}, medium-IL).";
                return true;
            }

            try
            {
                // Fallback: explorer.exe delegates to the running non-elevated desktop shell
                using Process? exp = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{exePath}\"")
                {
                    UseShellExecute = false
                });
                message = $"Relaunched AutoPowerPlan.exe (via explorer.exe; token fallback reason: {shellErr}).";
                return true;
            }
            catch (Exception ex)
            {
                message = $"Failed to relaunch AutoPowerPlan.exe (de-elevated): {shellErr}; explorer fallback: {ex.Message}";
                return false;
            }
        }

        try
        {
            var psi = new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                WorkingDirectory = workDir
            };
            Process? started = Process.Start(psi);
            message = started != null
                ? $"Relaunched AutoPowerPlan.exe (PID={started.Id})."
                : $"Started AutoPowerPlan.exe ({exePath}).";
            started?.Dispose();
            return true;
        }
        catch (Exception ex)
        {
            message = $"Failed to relaunch AutoPowerPlan.exe: {ex.Message}";
            return false;
        }
    }

    private static bool IsCurrentProcessElevated()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryLaunchDeElevatedViaShellToken(string exePath, string workingDir, out int pid, out string error)
    {
        pid = 0;
        error = string.Empty;
        IntPtr hShellProcess = IntPtr.Zero;
        IntPtr hShellToken = IntPtr.Zero;
        IntPtr hPrimaryToken = IntPtr.Zero;

        try
        {
            IntPtr shellHwnd = GetShellWindow();
            if (shellHwnd == IntPtr.Zero)
            {
                error = "GetShellWindow returned null";
                return false;
            }

            _ = GetWindowThreadProcessId(shellHwnd, out uint shellPid);
            if (shellPid == 0)
            {
                error = "Shell PID is 0";
                return false;
            }

            const uint ProcessQueryLimitedInfo = 0x1000;
            hShellProcess = OpenProcess(ProcessQueryLimitedInfo, false, shellPid);
            if (hShellProcess == IntPtr.Zero)
            {
                error = $"OpenProcess(shellPid={shellPid}) err={Marshal.GetLastWin32Error()}";
                return false;
            }

            const uint TokenDuplicate = 0x0002;
            if (!OpenProcessToken(hShellProcess, TokenDuplicate, out hShellToken))
            {
                error = $"OpenProcessToken err={Marshal.GetLastWin32Error()}";
                return false;
            }

            const uint TokenAccess = 0x0001 | 0x0002 | 0x0008 | 0x0080 | 0x0100; // ASSIGN_PRIMARY | DUPLICATE | QUERY | ADJUST_DEFAULT | ADJUST_SESSIONID
            if (!DuplicateTokenEx(hShellToken, TokenAccess, IntPtr.Zero, 2 /* SecurityImpersonation */, 1 /* TokenPrimary */, out hPrimaryToken))
            {
                error = $"DuplicateTokenEx err={Marshal.GetLastWin32Error()}";
                return false;
            }

            var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
            const uint LogonWithProfile = 0x00000001;
            if (!CreateProcessWithTokenW(
                    hPrimaryToken,
                    LogonWithProfile,
                    exePath,
                    null,
                    0,
                    IntPtr.Zero,
                    string.IsNullOrWhiteSpace(workingDir) ? null : workingDir,
                    ref si,
                    out PROCESS_INFORMATION pi))
            {
                error = $"CreateProcessWithTokenW err={Marshal.GetLastWin32Error()}";
                return false;
            }

            pid = (int)pi.dwProcessId;
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (hPrimaryToken != IntPtr.Zero) CloseHandle(hPrimaryToken);
            if (hShellToken != IntPtr.Zero) CloseHandle(hShellToken);
            if (hShellProcess != IntPtr.Zero) CloseHandle(hShellProcess);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        IntPtr hExistingToken,
        uint dwDesiredAccess,
        IntPtr lpTokenAttributes,
        int ImpersonationLevel,
        int TokenType,
        out IntPtr phNewToken);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(
        IntPtr hToken,
        uint dwLogonFlags,
        string? lpApplicationName,
        string? lpCommandLine,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFOW lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
