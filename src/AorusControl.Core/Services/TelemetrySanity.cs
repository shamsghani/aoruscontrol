namespace AorusControl.Core.Services;

/// <summary>
/// Filters physically impossible hardware readings (e.g. 590 W NVML transients) and
/// distinguishes EC getGpuTemp1=0 during dGPU Optimus D3 sleep from real sensor faults.
/// </summary>
public static class TelemetrySanity
{
    public const double MaxPlausibleGpuPowerWatts = 220.0;
    public const double MinPlausiblePowerLimitWatts = 5.0;
    public const double MaxPlausiblePowerLimitWatts = 250.0;
    public const int MinPlausibleTempC = 1;
    public const int MaxPlausibleTempC = 125;
    public const int StallTachUnderflowRpmThreshold = 6800;

    public static int? SanitizeFanRpm(int? rawRpm, int? dutyRaw)
    {
        if (!rawRpm.HasValue || rawRpm.Value < 0)
            return null;

        if (dutyRaw == 0 && rawRpm.Value >= StallTachUnderflowRpmThreshold)
            return null;

        return rawRpm.Value;
    }

    public static double? SanitizeGpuPowerWatts(double? rawPowerW, out double? rejectedPowerW)
    {
        rejectedPowerW = null;
        if (!rawPowerW.HasValue)
            return null;

        double val = rawPowerW.Value;
        if (double.IsNaN(val) || double.IsInfinity(val) || val < 0.0 || val > MaxPlausibleGpuPowerWatts)
        {
            rejectedPowerW = val;
            return null;
        }

        return val;
    }

    public static double? SanitizePowerLimitWatts(double? rawLimitW)
    {
        if (!rawLimitW.HasValue)
            return null;

        double val = rawLimitW.Value;
        if (double.IsNaN(val) || double.IsInfinity(val) || val < MinPlausiblePowerLimitWatts || val > MaxPlausiblePowerLimitWatts)
            return null;

        return val;
    }

    public static int? SanitizeEcGpuTempC(int? rawEcGpuTempC, out bool isSleepingZero)
    {
        isSleepingZero = false;
        if (!rawEcGpuTempC.HasValue)
            return null;

        int val = rawEcGpuTempC.Value;
        if (val == 0)
        {
            isSleepingZero = true;
            return null;
        }

        if (val < MinPlausibleTempC || val > MaxPlausibleTempC)
            return null;

        return val;
    }

    public static int? SanitizeTempC(int? rawTempC)
    {
        if (!rawTempC.HasValue)
            return null;

        int val = rawTempC.Value;
        return val >= MinPlausibleTempC && val <= MaxPlausibleTempC ? val : null;
    }
}
