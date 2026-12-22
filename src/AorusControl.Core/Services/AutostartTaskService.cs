using System.Diagnostics;
using System.Security;
using System.Text;

namespace AorusControl.Core.Services;

public interface ISchtasksRunner
{
    (int ExitCode, string StdOut, string StdErr) Run(string arguments);
}

public sealed class LiveSchtasksRunner : ISchtasksRunner
{
    public (int ExitCode, string StdOut, string StdErr) Run(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using Process? p = Process.Start(psi);
            if (p == null)
                return (-1, string.Empty, "Failed to start schtasks.exe");

            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(10_000);
            return (p.ExitCode, stdout.Trim(), stderr.Trim());
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }
}

public sealed record AutostartTaskOpResult(bool Success, string Message);

public sealed record AutostartTaskQueryResult(bool IsInstalled, bool StartMinimized, string StatusText);

/// <summary>
/// Manages Zero-UAC elevated logon autostart via Windows Task Scheduler XML.
/// Strictly refuses registration unless running elevated from an ACL-hardened install path.
/// </summary>
public static class AutostartTaskService
{
    public const string TaskName = @"\AorusControl\AorusControlElevatedAutostart";
    public const string StartMinimizedArg = "--start-minimized";

    public static string BuildTaskXml(string exePath, string arguments, string? userId = null)
    {
        string workDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
        string escExe = SecurityElement.Escape(exePath) ?? string.Empty;
        string escArgs = SecurityElement.Escape(arguments ?? string.Empty) ?? string.Empty;
        string escDir = SecurityElement.Escape(workDir) ?? string.Empty;
        string userBlock = !string.IsNullOrWhiteSpace(userId)
            ? $"\r\n      <UserId>{SecurityElement.Escape(userId)}</UserId>"
            : string.Empty;
        string argsElement = !string.IsNullOrWhiteSpace(arguments)
            ? $"\r\n      <Arguments>{escArgs}</Arguments>"
            : string.Empty;

        return
            "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
            "  <RegistrationInfo>\r\n" +
            "    <Description>AorusControl zero-UAC elevated logon autostart</Description>\r\n" +
            "  </RegistrationInfo>\r\n" +
            "  <Triggers>\r\n" +
            "    <LogonTrigger>\r\n" +
            "      <Enabled>true</Enabled>\r\n" +
            "      <Delay>PT5S</Delay>" + userBlock + "\r\n" +
            "    </LogonTrigger>\r\n" +
            "  </Triggers>\r\n" +
            "  <Principals>\r\n" +
            "    <Principal id=\"Author\">\r\n" +
            "      <LogonType>InteractiveToken</LogonType>\r\n" +
            "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
            "    </Principal>\r\n" +
            "  </Principals>\r\n" +
            "  <Settings>\r\n" +
            "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
            "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
            "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
            "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
            "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
            "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
            "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
            "    <Enabled>true</Enabled>\r\n" +
            "    <Hidden>false</Hidden>\r\n" +
            "    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
            "    <WakeToRun>false</WakeToRun>\r\n" +
            "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
            "    <Priority>5</Priority>\r\n" +
            "  </Settings>\r\n" +
            "  <Actions Context=\"Author\">\r\n" +
            "    <Exec>\r\n" +
            $"      <Command>{escExe}</Command>{argsElement}\r\n" +
            $"      <WorkingDirectory>{escDir}</WorkingDirectory>\r\n" +
            "    </Exec>\r\n" +
            "  </Actions>\r\n" +
            "</Task>\r\n";
    }

    public static AutostartTaskOpResult Register(
        string exePath,
        bool startMinimized,
        bool isAdmin,
        ISchtasksRunner runner,
        bool requireProgramFilesPrefix = true,
        string? programFilesOverride = null,
        string? userId = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        if (!isAdmin)
            return new AutostartTaskOpResult(false, "Autostart refused: Administrator privileges required.");

        if (!InstallSecurityValidator.TryValidateElevatedInstallPath(
                exePath, requireProgramFilesPrefix, out string secErr, programFilesOverride))
        {
            return new AutostartTaskOpResult(false, secErr);
        }

        string xml = BuildTaskXml(Path.GetFullPath(exePath), startMinimized ? StartMinimizedArg : string.Empty, userId);
        string tmpXml = Path.Combine(Path.GetTempPath(), $"aorus-autostart-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tmpXml, xml, Encoding.Unicode);
            var (rc, stdout, stderr) = runner.Run($"/Create /TN \"{TaskName}\" /XML \"{tmpXml}\" /F");
            if (rc == 0)
            {
                string mode = startMinimized ? "hidden in tray" : "visible window";
                return new AutostartTaskOpResult(true, $"Registered elevated autostart task ({mode}).");
            }
            string err = !string.IsNullOrWhiteSpace(stderr) ? stderr : stdout;
            return new AutostartTaskOpResult(false, $"schtasks /Create failed (rc={rc}): {err}");
        }
        catch (Exception ex)
        {
            return new AutostartTaskOpResult(false, $"Failed to register autostart task: {ex.Message}");
        }
        finally
        {
            try { if (File.Exists(tmpXml)) File.Delete(tmpXml); } catch { /* ignore */ }
        }
    }

    public static AutostartTaskOpResult Unregister(bool isAdmin, ISchtasksRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        if (!isAdmin)
            return new AutostartTaskOpResult(false, "Autostart removal refused: Administrator privileges required.");

        var (rc, stdout, stderr) = runner.Run($"/Delete /TN \"{TaskName}\" /F");
        if (rc == 0)
            return new AutostartTaskOpResult(true, "Removed elevated autostart task.");

        string combined = $"{stdout} {stderr}";
        if (combined.Contains("cannot find", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return new AutostartTaskOpResult(true, "Autostart task was already absent.");
        }

        return new AutostartTaskOpResult(false, $"schtasks /Delete failed (rc={rc}): {combined.Trim()}");
    }

    public static AutostartTaskQueryResult QueryStatus(ISchtasksRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        var (rc, stdout, stderr) = runner.Run($"/Query /TN \"{TaskName}\" /XML");
        if (rc != 0)
        {
            string msg = $"{stdout} {stderr}";
            if (msg.Contains("cannot find", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
            {
                return new AutostartTaskQueryResult(false, false, "Not registered");
            }
            return new AutostartTaskQueryResult(false, false, "Unavailable (check Task Scheduler)");
        }

        bool startMin = stdout.Contains(StartMinimizedArg, StringComparison.OrdinalIgnoreCase);
        return new AutostartTaskQueryResult(
            true,
            startMin,
            startMin ? "Registered (elevated, start minimized)" : "Registered (elevated, show window)");
    }
}
