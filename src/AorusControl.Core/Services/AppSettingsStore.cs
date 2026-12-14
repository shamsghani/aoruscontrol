using System.Text;
using System.Text.Json;
using AorusControl.Core.Hardware;

namespace AorusControl.Core.Services;

/// <summary>
/// Persists CPU power-plan and frequency-cap configuration to JSON (UTF-8 without BOM).
/// </summary>
public static class AppSettingsStore
{
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "aorus-settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public static CpuCapConfig Load(string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        if (!File.Exists(target))
            return new CpuCapConfig();

        try
        {
            string json = File.ReadAllText(target, Encoding.UTF8);
            CpuCapConfig? loaded = JsonSerializer.Deserialize<CpuCapConfig>(json, JsonOpts);
            if (loaded == null)
                return new CpuCapConfig();

            return loaded with
            {
                BasePlanName = string.IsNullOrWhiteSpace(loaded.BasePlanName)
                    ? WindowsPowerController.DefaultBasePlanName
                    : loaded.BasePlanName,
                AcProfile = loaded.AcProfile ?? new CpuFreqCapProfile(2800, 3600),
                BatteryProfile = loaded.BatteryProfile ?? new CpuFreqCapProfile(2200, 2800),
                GovernorClamp = loaded.GovernorClamp ?? new CpuFreqCapProfile(2000, 2400)
            };
        }
        catch
        {
            return new CpuCapConfig();
        }
    }

    public static void Save(CpuCapConfig config, string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(config, JsonOpts);
        File.WriteAllText(target, json, new UTF8Encoding(false));
    }
}
