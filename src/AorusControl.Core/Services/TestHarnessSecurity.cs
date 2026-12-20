using System.Security.AccessControl;
using System.Security.Principal;

namespace AorusControl.Core.Services;

/// <summary>
/// Enforces that an elevated test-harness process only reads automation commands from a
/// locked, admin-owned directory whose DACL grants access exclusively to Administrators/SYSTEM.
/// </summary>
public static class TestHarnessSecurity
{
    public static readonly SecurityIdentifier AdminSid = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    public static readonly SecurityIdentifier SystemSid = new(WellKnownSidType.LocalSystemSid, null);

    public static bool TryValidateAdminOnlyCommandPath(string? filePath, bool isAdministrator, out string error)
    {
        if (!isAdministrator)
        {
            error = "Test harness rejected: process is not running as Administrator.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(filePath) || !Path.IsPathFullyQualified(filePath))
        {
            error = "Test harness rejected: command file path must be fully qualified.";
            return false;
        }

        string fullPath = Path.GetFullPath(filePath);
        string? dirPath = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
        {
            error = $"Test harness rejected: parent directory does not exist ({dirPath ?? "<null>"}).";
            return false;
        }

        try
        {
            // Reject symlinks/junctions anywhere along the directory chain or on the target file.
            var dirInfo = new DirectoryInfo(dirPath);
            for (DirectoryInfo? cur = dirInfo; cur != null; cur = cur.Parent)
            {
                if ((cur.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    error = $"Test harness rejected: reparse point detected in path '{cur.FullName}'.";
                    return false;
                }
            }

            DirectorySecurity dirSec = dirInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            if (!ValidateAclRules(
                    dirSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                    dirSec.AreAccessRulesProtected,
                    dirSec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)),
                    $"directory '{dirPath}'",
                    out error))
            {
                return false;
            }

            if (File.Exists(fullPath))
            {
                var fileInfo = new FileInfo(fullPath);
                if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    error = $"Test harness rejected: command file is a reparse point ('{fullPath}').";
                    return false;
                }

                FileSecurity fileSec = fileInfo.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
                if (!ValidateAclRules(
                        fileSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                        isProtected: true, // Protected parent + explicit Allow-only check ensures no inherited non-admin ACEs
                        fileSec.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)),
                        $"command file '{fullPath}'",
                        out error))
                {
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            error = $"Test harness ACL check failed: {ex.Message}";
            return false;
        }
    }

    public static bool ValidateAclRules(
        SecurityIdentifier? owner,
        bool isProtected,
        AuthorizationRuleCollection rules,
        string targetLabel,
        out string error)
    {
        if (!IsPrivilegedSid(owner))
        {
            error = $"Test harness rejected: {targetLabel} owner ({owner?.Value ?? "<null>"}) is not BuiltinAdministrators or LocalSystem.";
            return false;
        }

        if (!isProtected)
        {
            error = $"Test harness rejected: {targetLabel} must have ACL inheritance disabled.";
            return false;
        }

        bool hasAdminOrSystemAllow = false;
        foreach (AuthorizationRule rule in rules)
        {
            if (rule is not FileSystemAccessRule fsRule)
                continue;

            if (fsRule.AccessControlType != AccessControlType.Allow)
                continue;

            var sid = fsRule.IdentityReference as SecurityIdentifier;
            if (!IsPrivilegedSid(sid))
            {
                string acct = ResolveAccountName(fsRule.IdentityReference);
                error = $"Test harness rejected: {targetLabel} grants Allow access to non-admin principal '{acct}' ({sid?.Value ?? "?"}).";
                return false;
            }

            hasAdminOrSystemAllow = true;
        }

        if (!hasAdminOrSystemAllow)
        {
            error = $"Test harness rejected: {targetLabel} has no Administrators/SYSTEM Allow rules.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsPrivilegedSid(SecurityIdentifier? sid) =>
        sid != null && (sid == AdminSid || sid == SystemSid);

    private static string ResolveAccountName(IdentityReference id)
    {
        try { return id.Translate(typeof(NTAccount)).Value; }
        catch { return id.Value; }
    }
}
