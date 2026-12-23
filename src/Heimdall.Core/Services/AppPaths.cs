namespace Heimdall.Core.Services;

/// <summary>
/// Centralizes install-path, state-directory, and sibling watchdog resolution.
/// Portable/dev builds keep state alongside the binary; canonical %ProgramFiles%\Heimdall
/// installs store writable state and logs under %ProgramData%\Heimdall\State.
/// </summary>
public static class AppPaths
{
    public const string WatchdogExeName = "heimdall-failsafe.exe";

    public static string CanonicalInstallDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Heimdall");

    public static string ProgramDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Heimdall");

    public static string ProgramDataStateDirectory =>
        Path.Combine(ProgramDataRoot, "State");

    public static bool IsInsideDirectory(string? candidatePath, string? rootDir)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(rootDir))
            return false;

        try
        {
            string normCandidate = NormalizeDirPath(Path.GetFullPath(candidatePath));
            string normRoot = NormalizeDirPath(Path.GetFullPath(rootDir));
            return normCandidate.Equals(normRoot, StringComparison.OrdinalIgnoreCase) ||
                   normCandidate.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsProgramFilesInstall(string? baseDir = null, string? programFilesOverride = null)
    {
        string dir = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        string canonical = !string.IsNullOrWhiteSpace(programFilesOverride)
            ? Path.Combine(programFilesOverride, "Heimdall")
            : CanonicalInstallDirectory;
        return IsInsideDirectory(dir, canonical);
    }

    public static string ResolveSettingsPath(
        string? baseDir = null,
        string? programFilesOverride = null,
        string? programDataOverride = null)
    {
        string dir = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        if (IsProgramFilesInstall(dir, programFilesOverride))
        {
            string stateDir = ResolveProgramDataStateDirectory(programDataOverride);
            return Path.Combine(stateDir, "heimdall-settings.json");
        }
        return Path.Combine(dir, "heimdall-settings.json");
    }

    public static string ResolveLogsDirectory(
        string? baseDir = null,
        string? programFilesOverride = null,
        string? programDataOverride = null)
    {
        string dir = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        if (IsProgramFilesInstall(dir, programFilesOverride))
        {
            string stateDir = ResolveProgramDataStateDirectory(programDataOverride);
            return Path.Combine(stateDir, "logs");
        }
        return Path.Combine(dir, "logs");
    }

    /// <summary>
    /// Resolves heimdall-failsafe.exe strictly as a non-reparse sibling in Release / ProgramFiles installs.
    /// Parent-directory traversal is allowed only when allowDevTreeFallback is explicitly true (Debug builds).
    /// </summary>
    public static string? ResolveWatchdogExePath(
        string? baseDir = null,
        bool allowDevTreeFallback = false,
        string? programFilesOverride = null)
    {
        string dir = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        if (!Directory.Exists(dir))
            return null;

        try
        {
            var dirInfo = new DirectoryInfo(dir);
            if ((dirInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                return null;

            string sibling = Path.Combine(dirInfo.FullName, WatchdogExeName);
            if (File.Exists(sibling))
            {
                var fileInfo = new FileInfo(sibling);
                if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                    return null;
                return fileInfo.FullName;
            }
        }
        catch
        {
            return null;
        }

        if (!allowDevTreeFallback || IsProgramFilesInstall(dir, programFilesOverride))
            return null;

        DirectoryInfo? cur = new(dir);
        while (cur != null)
        {
            string candidate = Path.Combine(
                cur.FullName,
                "src",
                "Heimdall.Failsafe",
                "bin",
                "Debug",
                "net8.0-windows",
                WatchdogExeName);
            if (File.Exists(candidate))
            {
                var info = new FileInfo(candidate);
                if ((info.Attributes & FileAttributes.ReparsePoint) == 0)
                    return info.FullName;
            }
            cur = cur.Parent;
        }

        return null;
    }

    private static string ResolveProgramDataStateDirectory(string? programDataOverride) =>
        !string.IsNullOrWhiteSpace(programDataOverride)
            ? Path.Combine(programDataOverride, "Heimdall", "State")
            : ProgramDataStateDirectory;

    private static string NormalizeDirPath(string fullPath)
    {
        string trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed + Path.DirectorySeparatorChar;
    }
}
