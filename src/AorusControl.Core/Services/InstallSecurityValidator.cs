using System.Security.AccessControl;
using System.Security.Principal;

namespace AorusControl.Core.Services;

/// <summary>
/// Validates that an executable path and its parent directory are safe for Zero-UAC
/// elevated Task Scheduler autostart registration (no user-writable ACEs, no reparse points,
/// privileged owner, sibling watchdog present, and optionally canonical %ProgramFiles%\AorusControl).
/// </summary>
public static class InstallSecurityValidator
{
    public static readonly SecurityIdentifier TrustedInstallerSid =
        new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

    // Atomic write/modify/delete/ownership bits ONLY (never composite Write/Modify/FullControl,
    // which share Read/Execute/Synchronize bits and would false-positive on BUILTIN\Users RX ACEs).
    public const FileSystemRights ForbiddenNonAdminWriteRights =
        FileSystemRights.WriteData |
        FileSystemRights.CreateFiles |
        FileSystemRights.AppendData |
        FileSystemRights.CreateDirectories |
        FileSystemRights.WriteExtendedAttributes |
        FileSystemRights.WriteAttributes |
        FileSystemRights.DeleteSubdirectoriesAndFiles |
        FileSystemRights.Delete |
        FileSystemRights.ChangePermissions |
        FileSystemRights.TakeOwnership;

    public static bool TryValidateElevatedInstallPath(
        string? exePath,
        bool requireProgramFilesPrefix,
        out string error,
        string? programFilesOverride = null)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !Path.IsPathFullyQualified(exePath))
        {
            error = "Autostart refused: executable path must be fully qualified.";
            return false;
        }

        string fullExe;
        string? dirPath;
        try
        {
            fullExe = Path.GetFullPath(exePath);
            dirPath = Path.GetDirectoryName(fullExe);
        }
        catch (Exception ex)
        {
            error = $"Autostart refused: invalid path ({ex.Message}).";
            return false;
        }

        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
        {
            error = $"Autostart refused: install directory does not exist ({dirPath ?? "<null>"}).";
            return false;
        }

        if (!File.Exists(fullExe))
        {
            error = $"Autostart refused: executable not found ({fullExe}).";
            return false;
        }

        if (requireProgramFilesPrefix && !AppPaths.IsProgramFilesInstall(dirPath, programFilesOverride))
        {
            string expected = !string.IsNullOrWhiteSpace(programFilesOverride)
                ? Path.Combine(programFilesOverride, "AorusControl")
                : AppPaths.CanonicalInstallDirectory;
            error = $"Autostart refused: elevated autostart requires install inside '{expected}'.";
            return false;
        }

        string siblingWatchdog = Path.Combine(dirPath, AppPaths.WatchdogExeName);
        if (!File.Exists(siblingWatchdog))
        {
            error = $"Autostart refused: sibling '{AppPaths.WatchdogExeName}' missing next to executable.";
            return false;
        }

        try
        {
            var exeInfo = new FileInfo(fullExe);
            if ((exeInfo.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                error = $"Autostart refused: executable is a reparse point ('{fullExe}').";
                return false;
            }

            var wdInfo = new FileInfo(siblingWatchdog);
            if ((wdInfo.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                error = $"Autostart refused: sibling watchdog is a reparse point ('{siblingWatchdog}').";
                return false;
            }

            var dirInfo = new DirectoryInfo(dirPath);
            for (DirectoryInfo? cur = dirInfo; cur != null; cur = cur.Parent)
            {
                if ((cur.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    error = $"Autostart refused: reparse point detected in install path '{cur.FullName}'.";
                    return false;
                }
            }

            DirectorySecurity dirSec = dirInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            if (!ValidateWriteSafeAclRules(
                    dirSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                    dirSec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)),
                    $"install directory '{dirPath}'",
                    out error))
            {
                return false;
            }

            FileSecurity exeSec = exeInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            if (!ValidateWriteSafeAclRules(
                    exeSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                    exeSec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)),
                    $"executable '{fullExe}'",
                    out error))
            {
                return false;
            }

            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            error = $"Autostart refused: ACL check failed ({ex.Message}).";
            return false;
        }
    }

    /// <summary>
    /// Ensures owner is privileged (Administrators, SYSTEM, or TrustedInstaller) and no
    /// non-privileged principal has write/modify/delete/ownership Allow rights.
    /// Read/Execute for Users is permitted to match canonical %ProgramFiles% ACLs.
    /// </summary>
    public static bool ValidateWriteSafeAclRules(
        SecurityIdentifier? owner,
        AuthorizationRuleCollection rules,
        string targetLabel,
        out string error)
    {
        if (!IsPrivilegedSid(owner))
        {
            error = $"Autostart refused: {targetLabel} owner ({owner?.Value ?? "<null>"}) is not Administrators, SYSTEM, or TrustedInstaller.";
            return false;
        }

        foreach (AuthorizationRule rule in rules)
        {
            if (rule is not FileSystemAccessRule fsRule)
                continue;

            if (fsRule.AccessControlType != AccessControlType.Allow)
                continue;

            var sid = fsRule.IdentityReference as SecurityIdentifier;
            if (IsPrivilegedSid(sid))
                continue;

            if ((fsRule.FileSystemRights & ForbiddenNonAdminWriteRights) != 0)
            {
                string acct = ResolveAccountName(fsRule.IdentityReference);
                error = $"Autostart refused: {targetLabel} grants write/modify rights ({fsRule.FileSystemRights}) to non-admin principal '{acct}'.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static bool IsPrivilegedSid(SecurityIdentifier? sid) =>
        sid != null &&
        (sid == TestHarnessSecurity.AdminSid ||
         sid == TestHarnessSecurity.SystemSid ||
         sid == TrustedInstallerSid);

    private static string ResolveAccountName(IdentityReference id)
    {
        try { return id.Translate(typeof(NTAccount)).Value; }
        catch { return id.Value; }
    }
}
