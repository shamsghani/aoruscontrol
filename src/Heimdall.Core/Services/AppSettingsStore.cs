using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Heimdall.Core.Hardware;
using Heimdall.Core.Models;

namespace Heimdall.Core.Services;

/// <summary>
/// Persists Heimdall settings (schema v2 with automatic read-only migration from v1)
/// using atomic UTF-8 (no BOM) temp-file replacement, a .bak last-good backup, and
/// corrupt-file preservation.
/// </summary>
public static class AppSettingsStore
{
    public static string DefaultPath => AppPaths.ResolveSettingsPath();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static AppSettingsV2 LoadV2(string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        string bakPath = target + ".bak";

        if (!File.Exists(target))
        {
            if (File.Exists(bakPath))
            {
                AppSettingsV2? fromBak = TryLoadV2FromFile(bakPath);
                if (fromBak != null)
                    return fromBak;
            }
            return AppSettingsV2.CreateDefault();
        }

        AppSettingsV2? primary = TryLoadV2FromFile(target);
        if (primary != null)
            return primary;

        if (File.Exists(bakPath))
        {
            AppSettingsV2? fromBak = TryLoadV2FromFile(bakPath);
            if (fromBak != null)
                return fromBak;
        }

        PreserveCorruptFile(target);
        return AppSettingsV2.CreateDefault();
    }

    public static void SaveV2(AppSettingsV2 settings, string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        AppSettingsV2 sanitized = (settings ?? AppSettingsV2.CreateDefault()).Sanitize();

        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(sanitized, JsonOpts);
        byte[] bytes = new UTF8Encoding(false).GetBytes(json);
        string tmp = $"{target}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        string bakPath = target + ".bak";
        string bakTmp = $"{bakPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        bool savedPrimary = false;

        try
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    WatchdogProtocol.WriteBytesDurable(tmp, bytes);
                    File.Move(tmp, target, overwrite: true);
                    savedPrimary = true;
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 9)
                {
                    Thread.Sleep(25);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    break;
                }
            }

            if (!savedPrimary)
            {
                // Fallback in-place overwrite without truncating to 0 bytes before writing
                using var fs = new FileStream(target, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                fs.Seek(0, SeekOrigin.Begin);
                fs.Write(bytes, 0, bytes.Length);
                fs.SetLength(bytes.Length);
                fs.Flush(flushToDisk: true);
                savedPrimary = true;
            }

            if (savedPrimary)
            {
                try
                {
                    WatchdogProtocol.WriteBytesDurable(bakTmp, bytes);
                    File.Move(bakTmp, bakPath, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Best-effort backup update
                }
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best-effort */ }
            try { if (File.Exists(bakTmp)) File.Delete(bakTmp); } catch { /* best-effort */ }
        }
    }

    public static void SaveMarkEventHotkeyOnly(HotkeyBindingSettings binding, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(binding);
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        AppSettingsV2 existing = LoadV2(target);
        SaveV2(existing with { MarkEventHotkey = binding }, target);
    }

    public static void SaveStage7SettingsOnly(
        Func<Stage7BootRecoverySettings, Stage7BootRecoverySettings> updater,
        string? path = null)
    {
        ArgumentNullException.ThrowIfNull(updater);
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        AppSettingsV2 existing = LoadV2(target);
        Stage7BootRecoverySettings current = (existing.Stage7 ?? new Stage7BootRecoverySettings()).Sanitize();
        Stage7BootRecoverySettings updated = updater(current).Sanitize();
        SaveV2(existing with { Stage7 = updated }, target);
    }

    public static List<SetupPreset> SaveSetupsOnly(
        Func<List<SetupPreset>, List<SetupPreset>> updater,
        string? path = null)
    {
        ArgumentNullException.ThrowIfNull(updater);
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        AppSettingsV2 existing = LoadV2(target);
        List<SetupPreset> current = SetupPresetCatalog.SanitizeList(existing.Setups);
        List<SetupPreset> updated = SetupPresetCatalog.SanitizeList(updater(current));
        SaveV2(existing with { Setups = updated }, target);
        return updated;
    }

    public static CpuCapConfig Load(string? path = null) => LoadV2(path).ToLegacyCpuCapConfig();

    public static void Save(CpuCapConfig config, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        AppSettingsV2 existing = LoadV2(target);
        AppSettingsV2 merged = existing.WithMergedLegacyCpuCapConfig(config);
        SaveV2(merged, target);
    }

    private static AppSettingsV2? TryLoadV2FromFile(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            int schemaVersion = 1;
            if (TryGetPropertyIgnoreCase(doc.RootElement, "SchemaVersion", out JsonElement verElem) &&
                verElem.ValueKind == JsonValueKind.Number &&
                verElem.TryGetInt32(out int parsedVer))
            {
                schemaVersion = parsedVer;
            }

            if (schemaVersion >= AppSettingsV2.CurrentSchemaVersion)
            {
                string normalizedJson = NormalizeLegacyEcoProfileNames(json);
                AppSettingsV2? loadedV2 = JsonSerializer.Deserialize<AppSettingsV2>(normalizedJson, JsonOpts);
                return loadedV2?.Sanitize();
            }

            CpuCapConfig? legacy = JsonSerializer.Deserialize<CpuCapConfig>(json, JsonOpts);
            if (legacy == null)
                return null;

            return AppSettingsV2.CreateDefault()
                .WithMergedLegacyCpuCapConfig(legacy)
                .Sanitize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static string NormalizeLegacyEcoProfileNames(string json)
    {
        JsonNode? rootNode = JsonNode.Parse(json);
        if (rootNode is not JsonObject root)
            return json;

        bool changed = false;

        string? selectedKey = FindPropertyNameIgnoreCase(root, "SelectedPowerProfile");
        if (selectedKey != null &&
            root[selectedKey] is JsonValue selVal &&
            selVal.TryGetValue(out string? selStr) &&
            string.Equals(selStr, "Eco", StringComparison.OrdinalIgnoreCase))
        {
            root[selectedKey] = nameof(PowerProfileId.Efficiency);
            changed = true;
        }

        string? profilesKey = FindPropertyNameIgnoreCase(root, "PowerProfiles");
        if (profilesKey != null && root[profilesKey] is JsonObject profilesObj)
        {
            string? ecoKey = FindPropertyNameIgnoreCase(profilesObj, "Eco");
            string? effKey = FindPropertyNameIgnoreCase(profilesObj, nameof(PowerProfileId.Efficiency));
            if (ecoKey != null && effKey == null)
            {
                JsonNode? ecoNode = profilesObj[ecoKey];
                profilesObj.Remove(ecoKey);
                if (ecoNode is JsonObject ecoObj)
                {
                    string? idKey = FindPropertyNameIgnoreCase(ecoObj, "Id");
                    if (idKey != null)
                        ecoObj[idKey] = nameof(PowerProfileId.Efficiency);

                    string? nameKey = FindPropertyNameIgnoreCase(ecoObj, "DisplayName");
                    if (nameKey != null &&
                        ecoObj[nameKey] is JsonValue nameVal &&
                        nameVal.TryGetValue(out string? nameStr) &&
                        string.Equals(nameStr, "Eco", StringComparison.OrdinalIgnoreCase))
                    {
                        ecoObj[nameKey] = "Efficiency";
                    }
                }
                profilesObj[nameof(PowerProfileId.Efficiency)] = ecoNode;
                changed = true;
            }
        }

        return changed ? root.ToJsonString(JsonOpts) : json;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? FindPropertyNameIgnoreCase(JsonObject obj, string name)
    {
        foreach (KeyValuePair<string, JsonNode?> kv in obj)
        {
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                return kv.Key;
        }
        return null;
    }

    private static void PreserveCorruptFile(string path)
    {
        try
        {
            string dir = Path.GetDirectoryName(path) ?? string.Empty;
            string stem = Path.GetFileNameWithoutExtension(path);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string backupName = $"{stem}.corrupt-{stamp}.json";
            string dest = string.IsNullOrEmpty(dir) ? backupName : Path.Combine(dir, backupName);
            File.Copy(path, dest, overwrite: true);
        }
        catch
        {
            // Best-effort preservation
        }
    }
}
