namespace AorusControl.Core.Services;

public sealed record AcBatteryDrainState(
    bool IsConfirmedDrain,
    bool IsSuspectedSignFlip,
    int DroppedMWh,
    double ElapsedSec);

/// <summary>
/// Distinguishes genuine AC battery drain (sustained drop in RemainingCapacity mWh)
/// from ChargeStop-80% EC _BST sign-flip artifacts (negative rate with flat/rising mWh).
/// </summary>
public sealed class AcBatteryDrainTracker
{
    public const double NegativeRateThresholdWatts = -1.0;
    public const double MinConfirmDurationSec = 20.0;
    public const int MinConfirmedDropMWh = 60;
    public const double FastConfirmDurationSec = 10.0;
    public const int FastConfirmedDropMWh = 120;
    public const double SuspectedSignFlipSec = 15.0;

    private DateTime? _windowStartUtc;
    private int? _anchorRemainingMWh;

    public AcBatteryDrainState Update(
        DateTime nowUtc,
        bool? onAcPower,
        double? batteryRateWatts,
        int? batteryRemainingMWh)
    {
        if (onAcPower != true || !batteryRateWatts.HasValue || batteryRateWatts.Value >= NegativeRateThresholdWatts)
        {
            Reset();
            return new AcBatteryDrainState(false, false, 0, 0.0);
        }

        if (!batteryRemainingMWh.HasValue)
        {
            // Legacy/synthetic rows without remaining-capacity telemetry fall back to rate-based flagging.
            _windowStartUtc ??= nowUtc;
            double legacyElapsed = Math.Max(0.0, (nowUtc - _windowStartUtc.Value).TotalSeconds);
            return new AcBatteryDrainState(true, false, 0, legacyElapsed);
        }

        if (!_windowStartUtc.HasValue || !_anchorRemainingMWh.HasValue || batteryRemainingMWh.Value > _anchorRemainingMWh.Value)
        {
            _windowStartUtc = nowUtc;
            _anchorRemainingMWh = batteryRemainingMWh.Value;
        }

        double elapsed = Math.Max(0.0, (nowUtc - _windowStartUtc.Value).TotalSeconds);
        int dropped = Math.Max(0, _anchorRemainingMWh.Value - batteryRemainingMWh.Value);

        bool confirmed = (elapsed >= MinConfirmDurationSec && dropped >= MinConfirmedDropMWh)
                         || (elapsed >= FastConfirmDurationSec && dropped >= FastConfirmedDropMWh);
        bool signFlip = !confirmed && elapsed >= SuspectedSignFlipSec && dropped < MinConfirmedDropMWh;

        return new AcBatteryDrainState(confirmed, signFlip, dropped, elapsed);
    }

    public void Reset()
    {
        _windowStartUtc = null;
        _anchorRemainingMWh = null;
    }
}
