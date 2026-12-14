using System.Globalization;
using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public sealed record StateChange(string Key, string? OldValue, string? NewValue);

/// <summary>
/// Pure diffing and full read-only config snapshot builder for GCC toggle watching.
/// </summary>
public static class StateDiffer
{
    public static IReadOnlyList<StateChange> Diff(
        IReadOnlyDictionary<string, string> previous,
        IReadOnlyDictionary<string, string> current)
    {
        var keys = new SortedSet<string>(previous.Keys, StringComparer.Ordinal);
        foreach (string k in current.Keys)
            keys.Add(k);

        var changes = new List<StateChange>();
        foreach (string k in keys)
        {
            previous.TryGetValue(k, out string? oldVal);
            current.TryGetValue(k, out string? newVal);
            if (!string.Equals(oldVal, newVal, StringComparison.Ordinal))
                changes.Add(new StateChange(k, oldVal, newVal));
        }

        return changes;
    }

    public static Dictionary<string, string> BuildFullConfigState(
        GigabyteWmiReader wmi,
        NvmlReader? nvml,
        WindowsPowerReader power,
        ref double? lastEnforcedLimitW,
        out string? wmiError,
        out IReadOnlyCollection<string> unsupportedMethods)
    {
        var state = new Dictionary<string, string>(StringComparer.Ordinal);

        IReadOnlyDictionary<string, string> wmiState = wmi.ReadConfigState(out wmiError, out unsupportedMethods);
        foreach (var kv in wmiState)
            state[kv.Key] = kv.Value;

        PowerPlanTelemetry pwr = power.ReadSnapshot();
        state["Win.PowerPlan"] = pwr.ActivePlanName ?? "--";
        state["Win.OnAC"] = pwr.OnAcPower.HasValue ? (pwr.OnAcPower.Value ? "AC" : "DC") : "--";
        state["Win.PcoreMaxMHz"] = pwr.PcoreMaxFreqMHz?.ToString(CultureInfo.InvariantCulture) ?? "--";
        state["Win.EcoreMaxMHz"] = pwr.EcoreMaxFreqMHz?.ToString(CultureInfo.InvariantCulture) ?? "--";

        if (nvml != null)
        {
            GpuTelemetry gpu = nvml.ReadSnapshot();
            if (gpu.IsAvailable && gpu.EnforcedPowerLimitWatts.HasValue)
            {
                double limitW = gpu.EnforcedPowerLimitWatts.Value;
                if (!lastEnforcedLimitW.HasValue || Math.Abs(limitW - lastEnforcedLimitW.Value) >= 2.0)
                    lastEnforcedLimitW = Math.Round(limitW, 1);

                state["Nvml.EnforcedPowerLimitW"] = lastEnforcedLimitW.Value.ToString("F1", CultureInfo.InvariantCulture);
            }
            else if (!gpu.IsAvailable)
            {
                state["Nvml.Status"] = gpu.Error ?? "Unavailable";
            }
        }

        return state;
    }
}
