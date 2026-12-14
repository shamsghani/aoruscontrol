namespace AorusControl.Core.Models;

/// <summary>
/// Represents a single point on the EC 15-point step fan curve (indices 0..14).
/// </summary>
public sealed record FanCurvePoint(int Index, int TemperatureC, int DutyRaw)
{
    /// <summary>
    /// Converts raw AORUS EC duty (0..229) to percentage.
    /// </summary>
    public double DutyPercent => Math.Round(Math.Clamp(DutyRaw, 0, 229) / 229.0 * 100.0, 1);
}
