using System.Management;

namespace AorusControl.Core.Services;

public sealed record DmiSystemIdentity(
    string Manufacturer,
    string Model,
    string Sku,
    string BiosVersion)
{
    public static DmiSystemIdentity Unknown { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    public string Summary =>
        $"{Safe(Manufacturer)} {Safe(Model)} (SKU '{Safe(Sku)}', BIOS '{Safe(BiosVersion)}')";

    private static string Safe(string? v) => string.IsNullOrWhiteSpace(v) ? "Unknown" : v.Trim();
}

public sealed record VerifiedHardwareModel(
    string Manufacturer,
    string Model,
    string? Sku,
    string? VerifiedBios);

public sealed record HardwareCompatibilityResult(
    bool IsVerified,
    DmiSystemIdentity Identity,
    string BadgeText,
    string StatusReason,
    bool BiosDiffersFromTested,
    bool ModelMatched = false,
    bool RequiresBiosAcceptance = false,
    bool BiosAcceptedByUser = false);

public interface IDmiIdentityProvider
{
    DmiSystemIdentity ReadIdentity();
}

/// <summary>
/// Reads DMI/SMBIOS identity from root\cimv2 (Win32_ComputerSystem + Win32_BIOS).
/// Fails closed (returns Unknown) on any WMI error so unverified/unknown systems stay read-only.
/// </summary>
public sealed class LiveWmiDmiIdentityProvider : IDmiIdentityProvider
{
    public DmiSystemIdentity ReadIdentity()
    {
        string manufacturer = string.Empty;
        string model = string.Empty;
        string sku = string.Empty;
        string bios = string.Empty;

        try
        {
            using var csSearcher = new ManagementObjectSearcher(
                @"root\cimv2",
                "SELECT Manufacturer, Model, SystemSKUNumber FROM Win32_ComputerSystem");
            foreach (ManagementObject mo in csSearcher.Get())
            {
                manufacturer = mo["Manufacturer"]?.ToString()?.Trim() ?? string.Empty;
                model = mo["Model"]?.ToString()?.Trim() ?? string.Empty;
                sku = mo["SystemSKUNumber"]?.ToString()?.Trim() ?? string.Empty;
                break;
            }
        }
        catch
        {
            return DmiSystemIdentity.Unknown;
        }

        try
        {
            using var biosSearcher = new ManagementObjectSearcher(
                @"root\cimv2",
                "SELECT SMBIOSBIOSVersion FROM Win32_BIOS");
            foreach (ManagementObject mo in biosSearcher.Get())
            {
                bios = mo["SMBIOSBIOSVersion"]?.ToString()?.Trim() ?? string.Empty;
                break;
            }
        }
        catch
        {
            // BIOS version is informational warning only once Manufacturer/Model/SKU match.
        }

        return new DmiSystemIdentity(manufacturer, model, sku, bios);
    }
}

/// <summary>
/// Fail-closed DMI hardware compatibility gate. Any model not explicitly listed in
/// VerifiedModels runs strictly read-only (monitoring, telemetry, logging, probe, forensics);
/// all EC/GPU/power writes are refused with a clear reason.
/// </summary>
public static class HardwareCompatibilityGate
{
    public const string VerifiedBadgeText = "VERIFIED HW";
    public const string UnverifiedBadgeText = "UNVERIFIED (RO)";
    public const string BiosLockedBadgeText = "BIOS LOCK (RO)";
    public const string BiosAcceptedBadgeText = "BIOS ACCEPTED";

    public static IReadOnlyList<VerifiedHardwareModel> VerifiedModels { get; } =
    [
        new VerifiedHardwareModel(
            Manufacturer: "GIGABYTE",
            Model: "AORUS 16X ASG",
            Sku: "X6LASG",
            VerifiedBios: "FF2")
    ];

    public static HardwareCompatibilityResult EvaluateLive(
        IDmiIdentityProvider? provider = null,
        string? acceptedBiosVersion = null)
    {
        IDmiIdentityProvider resolved = provider ?? new LiveWmiDmiIdentityProvider();
        DmiSystemIdentity identity;
        try
        {
            identity = resolved.ReadIdentity() ?? DmiSystemIdentity.Unknown;
        }
        catch
        {
            identity = DmiSystemIdentity.Unknown;
        }
        return Evaluate(identity, VerifiedModels, acceptedBiosVersion);
    }

    public static HardwareCompatibilityResult Evaluate(
        DmiSystemIdentity? identity,
        IReadOnlyList<VerifiedHardwareModel>? allowlist = null,
        string? acceptedBiosVersion = null)
    {
        DmiSystemIdentity id = identity ?? DmiSystemIdentity.Unknown;
        IReadOnlyList<VerifiedHardwareModel> models = allowlist ?? VerifiedModels;

        string mfr = id.Manufacturer?.Trim() ?? string.Empty;
        string model = id.Model?.Trim() ?? string.Empty;
        string sku = id.Sku?.Trim() ?? string.Empty;
        string bios = id.BiosVersion?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(mfr) || string.IsNullOrEmpty(model))
        {
            return new HardwareCompatibilityResult(
                IsVerified: false,
                Identity: id,
                BadgeText: UnverifiedBadgeText,
                StatusReason: "UNVERIFIED MODEL (READ-ONLY): DMI/SMBIOS identity could not be read. All EC/GPU/power writes are refused. See docs/PORTING.md to probe and adapt.",
                BiosDiffersFromTested: false);
        }

        foreach (VerifiedHardwareModel candidate in models)
        {
            bool mfrMatch = string.Equals(mfr, candidate.Manufacturer.Trim(), StringComparison.OrdinalIgnoreCase);
            bool modelMatch = string.Equals(model, candidate.Model.Trim(), StringComparison.OrdinalIgnoreCase);
            if (!mfrMatch || !modelMatch)
                continue;

            bool skuOk = string.IsNullOrWhiteSpace(candidate.Sku) ||
                         string.IsNullOrEmpty(sku) ||
                         string.Equals(sku, candidate.Sku.Trim(), StringComparison.OrdinalIgnoreCase);
            if (!skuOk)
                continue;

            bool biosDiff = !string.IsNullOrWhiteSpace(candidate.VerifiedBios) &&
                            !string.IsNullOrEmpty(bios) &&
                            !string.Equals(bios, candidate.VerifiedBios.Trim(), StringComparison.OrdinalIgnoreCase);

            if (biosDiff)
            {
                bool biosAccepted = !string.IsNullOrWhiteSpace(acceptedBiosVersion) &&
                                    string.Equals(bios, acceptedBiosVersion.Trim(), StringComparison.OrdinalIgnoreCase);
                if (!biosAccepted)
                {
                    return new HardwareCompatibilityResult(
                        IsVerified: false,
                        Identity: id,
                        BadgeText: BiosLockedBadgeText,
                        StatusReason: $"BIOS MISMATCH (READ-ONLY): Verified model '{mfr} {model}', but BIOS '{bios}' differs from tested BIOS '{candidate.VerifiedBios}'. All EC/GPU/power writes are locked until you explicitly accept risk for BIOS '{bios}'.",
                        BiosDiffersFromTested: true,
                        ModelMatched: true,
                        RequiresBiosAcceptance: true,
                        BiosAcceptedByUser: false);
                }

                return new HardwareCompatibilityResult(
                    IsVerified: true,
                    Identity: id,
                    BadgeText: BiosAcceptedBadgeText,
                    StatusReason: $"BIOS '{bios}' risk explicitly accepted by user (tested baseline: '{candidate.VerifiedBios}'). Re-verify getters after BIOS updates.",
                    BiosDiffersFromTested: true,
                    ModelMatched: true,
                    RequiresBiosAcceptance: false,
                    BiosAcceptedByUser: true);
            }

            return new HardwareCompatibilityResult(
                IsVerified: true,
                Identity: id,
                BadgeText: VerifiedBadgeText,
                StatusReason: $"Verified hardware '{mfr} {model}' (SKU '{(string.IsNullOrEmpty(sku) ? "Unknown" : sku)}', BIOS '{(string.IsNullOrEmpty(bios) ? "Unknown" : bios)}').",
                BiosDiffersFromTested: false,
                ModelMatched: true,
                RequiresBiosAcceptance: false,
                BiosAcceptedByUser: false);
        }

        return new HardwareCompatibilityResult(
            IsVerified: false,
            Identity: id,
            BadgeText: UnverifiedBadgeText,
            StatusReason: $"UNVERIFIED MODEL (READ-ONLY): Detected '{mfr} {model}' (SKU '{(string.IsNullOrEmpty(sku) ? "Unknown" : sku)}', BIOS '{(string.IsNullOrEmpty(bios) ? "Unknown" : bios)}'). All EC/GPU/power writes are refused. See docs/PORTING.md to probe and adapt.",
            BiosDiffersFromTested: false);
    }

    public static bool TryAllowCliWrite(
        HardwareCompatibilityResult compat,
        string commandName,
        out string refusalMessage)
    {
        ArgumentNullException.ThrowIfNull(compat);
        if (compat.IsVerified)
        {
            refusalMessage = string.Empty;
            return true;
        }

        refusalMessage = $"REFUSED ({commandName}): {compat.StatusReason}";
        return false;
    }
}
