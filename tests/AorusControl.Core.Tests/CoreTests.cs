using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Core.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    public static int Main()
    {
        Run("ByteSwap16_DecodesExpectedRpm", ByteSwap16_DecodesExpectedRpm);
        Run("DutyToPercent_Maps0To229Scale", DutyToPercent_Maps0To229Scale);
        Run("InferFanMode_MatchesGccTruthTable", InferFanMode_MatchesGccTruthTable);
        Run("InferFanMode_HandlesNulls", InferFanMode_HandlesNulls);
        Run("ThermalGuard_TransitionsOkToWarnToDebouncedCutoff", ThermalGuard_TransitionsOkToWarnToDebouncedCutoff);
        Run("ThermalGuard_TripsImmediatelyOnSevereSpikeAndTracksPeaks", ThermalGuard_TripsImmediatelyOnSevereSpikeAndTracksPeaks);
        Run("CsvTelemetryLogger_WritesValidUtf8CsvWithImmediateFlush", CsvTelemetryLogger_WritesValidUtf8CsvWithImmediateFlush);
        Run("StateDiffer_DetectsChangedAddedRemovedSorted", StateDiffer_DetectsChangedAddedRemovedSorted);
        Run("GigabyteWmiWriter_ChargeArgsValidation", GigabyteWmiWriter_ChargeArgsValidation);
        Run("GigabyteWmiWriter_VerifyChargeReadback", GigabyteWmiWriter_VerifyChargeReadback);
        Run("GigabyteWmiWriter_FormatChargeMode", GigabyteWmiWriter_FormatChargeMode);
        Run("Governor_IgnoresSingleSpike", Governor_IgnoresSingleSpike);
        Run("Governor_TriggersWarningOn15sProjection", Governor_TriggersWarningOn15sProjection);
        Run("Governor_EscalatesWarnToClampAfter10sIfStillRising", Governor_EscalatesWarnToClampAfter10sIfStillRising);
        Run("Governor_ImmediateClampAboveClampThreshold", Governor_ImmediateClampAboveClampThreshold);
        Run("Governor_StepDownRequires30sContinuousBelowThreshold", Governor_StepDownRequires30sContinuousBelowThreshold);
        Run("Governor_DetectsMissingReadFaultAndRecovers", Governor_DetectsMissingReadFaultAndRecovers);
        Run("Governor_DetectsStuckSensorUnderActiveLoad", Governor_DetectsStuckSensorUnderActiveLoad);
        Run("GovernorDecisionLogger_WritesFlushedUtf8Log", GovernorDecisionLogger_WritesFlushedUtf8Log);
        Run("GigabyteWmiWriter_FixedFanDutyValidation", GigabyteWmiWriter_FixedFanDutyValidation);
        Run("WatchdogProtocol_StateAndHeartbeatRoundtrip", WatchdogProtocol_StateAndHeartbeatRoundtrip);
        Run("WindowsPowerController_CombineCapAndEffectiveCaps", WindowsPowerController_CombineCapAndEffectiveCaps);
        Run("PerCoreClockProbe_TopologyMasks", PerCoreClockProbe_TopologyMasks);
        Run("WindowsPowerController_ParseAndDiffQhExcludingFrequencyCaps", WindowsPowerController_ParseAndDiffQhExcludingFrequencyCaps);
        Run("AppSettingsStore_SaveAndLoadRoundtrip", AppSettingsStore_SaveAndLoadRoundtrip);
        Run("PowerEventDebouncer_Ignores0xAWhenAcUnchanged", PowerEventDebouncer_Ignores0xAWhenAcUnchanged);
        Run("PowerEventDebouncer_DeduplicatesDualAcDcSignals", PowerEventDebouncer_DeduplicatesDualAcDcSignals);
        Run("PowerEventDebouncer_CoalescesWakeBurstIntoSingleReapply", PowerEventDebouncer_CoalescesWakeBurstIntoSingleReapply);
        Run("GpuClockController_ParsesSupportedClocksAndValidatesRange", GpuClockController_ParsesSupportedClocksAndValidatesRange);
        Run("GpuClockController_ParsesCsvStatusAndMarkerRoundtrip", GpuClockController_ParsesCsvStatusAndMarkerRoundtrip);
        Run("TelemetrySanity_FiltersImpossiblePowerAndZeroGpuSleep", TelemetrySanity_FiltersImpossiblePowerAndZeroGpuSleep);
        Run("Governor_Ignores590WPowerTransientForActiveStuckCheck", Governor_Ignores590WPowerTransientForActiveStuckCheck);
        Run("Governor_TreatsSleepingGpuAsUnavailableWithoutFaultAndGovernsCpu", Governor_TreatsSleepingGpuAsUnavailableWithoutFaultAndGovernsCpu);
        Run("Governor_StillFaultsOnMissingGpuWhenAwakeOnAc", Governor_StillFaultsOnMissingGpuWhenAwakeOnAc);
        Run("Governor_PropagatesAcBatteryStateToEvalAndLogger", Governor_PropagatesAcBatteryStateToEvalAndLogger);
        Run("HwinfoSharedMemoryReader_MatchesExpectedSensorLabelsAndThrottleFlags", HwinfoSharedMemoryReader_MatchesExpectedSensorLabelsAndThrottleFlags);
        Run("CrashRecoveryInspector_IgnoresFastStartupAndParsesLastCsvRows", CrashRecoveryInspector_IgnoresFastStartupAndParsesLastCsvRows);
        Run("SessionAnalyzer_ComputesPeaksTimeAboveThresholdsAcDrainAndPredictorTimings", SessionAnalyzer_ComputesPeaksTimeAboveThresholdsAcDrainAndPredictorTimings);
        Run("NvmlReader_FormatThrottleMask_DecodesStandardAndExtendedBits", NvmlReader_FormatThrottleMask_DecodesStandardAndExtendedBits);
        Run("Governor_SuppressesColdStartSlopeWarningBelowArmFloorAndSingleTickBounce", Governor_SuppressesColdStartSlopeWarningBelowArmFloorAndSingleTickBounce);
        Run("Governor_ResetsStepDownTimerOnWarningEntry", Governor_ResetsStepDownTimerOnWarningEntry);
        Run("Governor_DoesNotFalseFaultOnSingleSensorEcoPlateauWhenCrossChecksMove", Governor_DoesNotFalseFaultOnSingleSensorEcoPlateauWhenCrossChecksMove);
        Run("Governor_FaultsOnMultiSensorFreezeOrHwinfoDivergenceOrLongPlateau", Governor_FaultsOnMultiSensorFreezeOrHwinfoDivergenceOrLongPlateau);
        Run("Governor_UsesHigherOfEcAndNvmlGpuTempForThresholds", Governor_UsesHigherOfEcAndNvmlGpuTempForThresholds);
        Run("HwinfoSharedMemoryReader_CapturesVrmBoardEcSsdAuxTempsAndExcludesPerCore", HwinfoSharedMemoryReader_CapturesVrmBoardEcSsdAuxTempsAndExcludesPerCore);
        Run("CompanionProcessDetector_MatchesExactAppsAndIgnoresIntelIgcc", CompanionProcessDetector_MatchesExactAppsAndIgnoresIntelIgcc);
        Run("SessionAnalyzer_SeparatesPowerLimitFromThermalThrottleAndReplaysGovernor", SessionAnalyzer_SeparatesPowerLimitFromThermalThrottleAndReplaysGovernor);

        Console.WriteLine();
        Console.WriteLine($"Tests complete: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void AssertEqual<T>(T expected, T actual, string? msg = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{msg ?? "AssertEqual failed"}: expected <{expected}>, got <{actual}>");
    }

    private static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new InvalidOperationException(msg);
    }

    private static void ByteSwap16_DecodesExpectedRpm()
    {
        AssertEqual(4286, GigabyteWmiReader.ByteSwap16(48656));
        AssertEqual(0, GigabyteWmiReader.ByteSwap16(0));
        AssertEqual(0x0201, GigabyteWmiReader.ByteSwap16(0x0102));
        AssertEqual(0x3412, GigabyteWmiReader.ByteSwap16(0x1234));
    }

    private static void DutyToPercent_Maps0To229Scale()
    {
        AssertEqual(0.0, GigabyteWmiReader.DutyToPercent(0));
        AssertEqual(100.0, GigabyteWmiReader.DutyToPercent(229));
        AssertEqual(59.0, GigabyteWmiReader.DutyToPercent(135));
        AssertEqual(100.0, GigabyteWmiReader.DutyToPercent(300));
        AssertEqual(0.0, GigabyteWmiReader.DutyToPercent(-5));
    }

    private static void InferFanMode_MatchesGccTruthTable()
    {
        AssertEqual("Eco", GigabyteWmiReader.InferFanMode(0, 0, 0, 1));
        AssertEqual("Normal", GigabyteWmiReader.InferFanMode(0, 0, 0, 0));
        AssertEqual("Power / Gaming", GigabyteWmiReader.InferFanMode(1, 0, 0, 0));
        AssertEqual("Fixed / Turbo", GigabyteWmiReader.InferFanMode(0, 1, 1, 0));
        AssertEqual("Custom Curve", GigabyteWmiReader.InferFanMode(0, 0, 1, 0));
        AssertEqual("Other (A=1 F=1 S=0 Q=0)", GigabyteWmiReader.InferFanMode(1, 1, 0, 0));
    }

    private static void InferFanMode_HandlesNulls()
    {
        AssertEqual("Unknown", GigabyteWmiReader.InferFanMode(null, 0, 0, 0));
    }

    private static void ThermalGuard_TransitionsOkToWarnToDebouncedCutoff()
    {
        var guard = new ThermalGuard
        {
            CpuWarnC = 88,
            CpuCutoffC = 92,
            GpuWarnC = 82,
            GpuCutoffC = 85,
            ConsecutiveSamplesRequired = 2
        };

        var (s1, _) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 65, Fan1Rpm = 2400, Fan2Rpm = 2300 },
            new GpuTelemetry { TempC = 55, PowerWatts = 25.0 });
        AssertEqual(GuardState.Ok, s1);

        var (s2, _) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 89 },
            new GpuTelemetry { TempC = 70 });
        AssertEqual(GuardState.Warning, s2);

        // 1st cutoff sample -> still Warning (ConsecutiveSamplesRequired=2 and < 95)
        var (s3, _) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 92 },
            new GpuTelemetry { TempC = 70 });
        AssertEqual(GuardState.Warning, s3);

        // 2nd consecutive cutoff sample -> Cutoff latched
        var (s4, msg4) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 92 },
            new GpuTelemetry { TempC = 70 });
        AssertEqual(GuardState.Cutoff, s4);
        AssertTrue(msg4.Contains("CUTOFF", StringComparison.Ordinal), "Expected CUTOFF in message");

        // Stays latched even when cooled until ResetCutoff()
        var (s5, _) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 60 },
            new GpuTelemetry { TempC = 50 });
        AssertEqual(GuardState.Cutoff, s5);

        guard.ResetCutoff();
        var (s6, _) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 60 },
            new GpuTelemetry { TempC = 50 });
        AssertEqual(GuardState.Ok, s6);
    }

    private static void ThermalGuard_TripsImmediatelyOnSevereSpikeAndTracksPeaks()
    {
        var guard = new ThermalGuard { GpuCutoffC = 85, ConsecutiveSamplesRequired = 2 };

        var (state, msg) = guard.Evaluate(
            new EcTelemetry { CpuTempC = 80, Fan1Rpm = 4100, Fan2Rpm = 3900 },
            new GpuTelemetry { TempC = 88, PowerWatts = 99.5 });

        AssertEqual(GuardState.Cutoff, state);
        AssertTrue(msg.Contains("GPU 88°C", StringComparison.Ordinal), "Expected GPU 88°C in message");
        AssertEqual(80, guard.PeakCpuC);
        AssertEqual(88, guard.PeakGpuC);
        AssertEqual(99.5, guard.PeakGpuPowerW);
        AssertEqual(4100, guard.PeakFan1Rpm);
        AssertEqual(3900, guard.PeakFan2Rpm);

        guard.ResetPeaks();
        AssertEqual((int?)null, guard.PeakCpuC);
        AssertEqual((int?)null, guard.PeakGpuC);
    }

    private static void CsvTelemetryLogger_WritesValidUtf8CsvWithImmediateFlush()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"aorus-test-{Guid.NewGuid():N}.csv");
        try
        {
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tempFile);
                var snap = new TelemetrySnapshot
                {
                    TimestampUtc = DateTime.UtcNow,
                    TimestampLocal = new DateTime(2026, 12, 10, 14, 0, 0),
                    Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 62, GpuTempC = 50, Fan1Rpm = 2333, Fan2Rpm = 2236, InferredFanMode = "Eco" },
                    Gpu = new GpuTelemetry { IsAvailable = true, TempC = 50, PowerWatts = 16.9, EnforcedPowerLimitWatts = 103.94, GraphicsClockMHz = 2175, MemoryClockMHz = 8001, PState = 0, GpuUtilPct = 12, ThrottleReasonsSummary = "GpuIdle" },
                    Power = new PowerPlanTelemetry { OnAcPower = true, BatteryPercent = 88, ActivePlanName = "Gaming (3.6GHz Cap)" },
                    GuardState = GuardState.Ok,
                    GuardMessage = "OK"
                };

                logger.Write(snap);
                AssertEqual(1, logger.RowCount);

                using var fs = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var sr = new StreamReader(fs);
                string content = sr.ReadToEnd();
                AssertTrue(!content.Contains('\0'), "Unexpected null byte in CSV");
            }

            byte[] raw = File.ReadAllBytes(tempFile);
            AssertTrue(!(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF), "Unexpected UTF-8 BOM");
            string[] lines = File.ReadAllLines(tempFile);
            AssertEqual(2, lines.Length);
            AssertEqual(lines[0].Split(',').Length, lines[1].Split(',').Length);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static void StateDiffer_DetectsChangedAddedRemovedSorted()
    {
        var prev = new Dictionary<string, string>
        {
            ["GetAutoFanStatus"] = "0",
            ["GetNvThermalTarget"] = "1",
            ["RemovedKey"] = "42"
        };
        var curr = new Dictionary<string, string>
        {
            ["GetAutoFanStatus"] = "0",
            ["GetNvThermalTarget"] = "0",
            ["AddedKey"] = "99"
        };

        AssertEqual(0, StateDiffer.Diff(prev, prev).Count);

        IReadOnlyList<StateChange> diff = StateDiffer.Diff(prev, curr);
        AssertEqual(3, diff.Count);
        AssertEqual("AddedKey", diff[0].Key);
        AssertEqual((string?)null, diff[0].OldValue);
        AssertEqual("99", diff[0].NewValue);

        AssertEqual("GetNvThermalTarget", diff[1].Key);
        AssertEqual("1", diff[1].OldValue);
        AssertEqual("0", diff[1].NewValue);

        AssertEqual("RemovedKey", diff[2].Key);
        AssertEqual("42", diff[2].OldValue);
        AssertEqual((string?)null, diff[2].NewValue);
    }

    private static void GigabyteWmiWriter_ChargeArgsValidation()
    {
        foreach (int pct in new[] { 50, 60, 80, 95 })
        {
            var (pol, stop) = GigabyteWmiWriter.BuildChargeLimitArgs(pct);
            AssertEqual((byte)4, pol);
            AssertEqual((byte)pct, stop);
        }

        foreach (int invalid in new[] { 49, 96 })
        {
            bool threw = false;
            try
            {
                _ = GigabyteWmiWriter.BuildChargeLimitArgs(invalid);
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            AssertTrue(threw, $"Expected ArgumentOutOfRangeException for {invalid}");
        }

        var (fullPol, fullStop) = GigabyteWmiWriter.BuildFullCapacityArgs();
        AssertEqual((byte)0, fullPol);
        AssertEqual((byte)100, fullStop);
    }

    private static void GigabyteWmiWriter_VerifyChargeReadback()
    {
        AssertTrue(GigabyteWmiWriter.VerifyChargeReadback(4, 60, 4, 60), "Expected Policy 4 Stop 60 match");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, 4, 80), "Expected Stop mismatch");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, 0, 60), "Expected Policy mismatch");

        AssertTrue(GigabyteWmiWriter.VerifyChargeReadback(0, 100, 0, 97), "Expected Policy 0 Stop 97 match");
        AssertTrue(GigabyteWmiWriter.VerifyChargeReadback(0, 100, 0, 100), "Expected Policy 0 Stop 100 match");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(0, 100, 0, 60), "Expected Policy 0 Stop 60 rejection");

        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, null, 60), "Null policy should fail");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, 4, null), "Null stop should fail");
    }

    private static void GigabyteWmiWriter_FormatChargeMode()
    {
        AssertEqual("Health (60%)", GigabyteWmiWriter.FormatChargeMode(4, 60));
        AssertEqual("Balanced (80%)", GigabyteWmiWriter.FormatChargeMode(4, 80));
        AssertEqual("Custom (75%)", GigabyteWmiWriter.FormatChargeMode(4, 75));
        AssertEqual("Full Capacity", GigabyteWmiWriter.FormatChargeMode(0, 97));
        AssertEqual("Unknown", GigabyteWmiWriter.FormatChargeMode(null, null));
    }

    private static GovernorEvaluation EvalAt(TemperatureGovernor gov, DateTime t0, int sec, int? cpu, int? gpu, double gpuPowerW = 10.0) =>
        gov.Evaluate(
            t0.AddSeconds(sec),
            new EcTelemetry { IsAvailable = cpu.HasValue, CpuTempC = cpu, GpuTempC = gpu },
            new GpuTelemetry { IsAvailable = gpu.HasValue, TempC = gpu, PowerWatts = gpuPowerW });

    private static void Governor_IgnoresSingleSpike()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        int[] seq = [65, 65, 99, 65, 65, 66, 65];
        for (int i = 0; i < seq.Length; i++)
        {
            GovernorEvaluation ev = EvalAt(gov, t0, i, seq[i], 55);
            AssertEqual(GovernorState.Normal, ev.State);
            AssertTrue((ev.Cpu.FilteredTempC ?? 0) <= 66.0, $"Spike leaked into filtered temp: {ev.Cpu.FilteredTempC}");
        }
    }

    private static void Governor_TriggersWarningOn15sProjection()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        // Steady +2C/s rise starting at 68C: past the 75C arm floor, 10s projection >= 95C confirms on 2nd tick before crossing 87C
        GovernorEvaluation? warnEval = null;
        for (int s = 0; s <= 9; s++)
        {
            GovernorEvaluation ev = EvalAt(gov, t0, s, 68 + 2 * s, 55, 45.0);
            if (ev.State == GovernorState.Warning && warnEval == null)
                warnEval = ev;
        }

        AssertTrue(warnEval != null, "Expected Warning triggered via 10s projection before crossing 87C");
        AssertEqual(GovernorAction.WouldRampFans, warnEval!.IntendedAction);
        AssertTrue((warnEval.Cpu.RawTempC ?? 999) < 87, $"Expected raw temp < 87C when projected warning fired, got {warnEval.Cpu.RawTempC}");
    }

    private static void Governor_EscalatesWarnToClampAfter10sIfStillRising()
    {
        // Case A: flat at 89C -> stays Warning, does NOT escalate to Clamp
        var govFlat = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        for (int s = 0; s < 5; s++)
            EvalAt(govFlat, t0, s, 88 + (s % 2), 60, 50.0);
        AssertEqual(GovernorState.Warning, govFlat.State);
        for (int s = 5; s <= 20; s++)
            EvalAt(govFlat, t0, s, 88 + (s % 2), 60, 50.0);
        AssertEqual(GovernorState.Warning, govFlat.State);

        // Case B: enters Warning at 88C and keeps rising slowly (+0.4C/s) -> escalates to Clamp after 10s
        var govRise = new TemperatureGovernor();
        for (int s = 0; s < 5; s++)
            EvalAt(govRise, t0, s, 84 + s, 60, 50.0); // reaches 88C at s=4
        GovernorEvaluation last = EvalAt(govRise, t0, 5, 89, 60, 50.0);
        for (int s = 6; s <= 18; s++)
        {
            int cpu = Math.Min(94, 88 + (s - 4) / 2); // stays <= 94C (< 95C hard clamp) while rising
            last = EvalAt(govRise, t0, s, cpu, 60, 50.0);
        }
        AssertEqual(GovernorState.Clamp, last.State);
    }

    private static void Governor_ImmediateClampAboveClampThreshold()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        EvalAt(gov, t0, 0, 80, 70, 50.0);
        EvalAt(gov, t0, 1, 96, 70, 50.0);
        GovernorEvaluation ev = EvalAt(gov, t0, 2, 96, 70, 50.0);
        AssertEqual(GovernorState.Clamp, ev.State);
        AssertEqual(GovernorAction.WouldClampPower, ev.IntendedAction);
    }

    private static void Governor_StepDownRequires30sContinuousBelowThreshold()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        // Enter Clamp via GPU > 85C
        EvalAt(gov, t0, 0, 70, 80, 60.0);
        EvalAt(gov, t0, 1, 70, 87, 60.0);
        EvalAt(gov, t0, 2, 70, 87, 60.0);
        AssertEqual(GovernorState.Clamp, gov.State);

        // Cool below 80/75 for 25s -> still Clamp
        for (int s = 3; s <= 28; s++)
            EvalAt(gov, t0, s, 65 + (s % 2), 60 + (s % 2), 15.0);
        AssertEqual(GovernorState.Clamp, gov.State);

        // Brief rise above CPU stepdown (>= 80C) resets 30s timer
        EvalAt(gov, t0, 29, 82, 60, 15.0);
        EvalAt(gov, t0, 30, 82, 60, 15.0);
        AssertEqual(GovernorState.Clamp, gov.State);

        // Cool for 25s -> still Clamp because timer reset
        for (int s = 31; s <= 55; s++)
            EvalAt(gov, t0, s, 65 + (s % 2), 60 + (s % 2), 15.0);
        AssertEqual(GovernorState.Clamp, gov.State);

        // At s=62 (31s below after reset at s=31) -> steps down Clamp -> Warning
        GovernorEvaluation stepWarn = EvalAt(gov, t0, 56, 65, 60, 15.0);
        for (int s = 57; s <= 63; s++)
        {
            stepWarn = EvalAt(gov, t0, s, 65 + (s % 2), 60 + (s % 2), 15.0);
            if (stepWarn.State == GovernorState.Warning) break;
        }
        AssertEqual(GovernorState.Warning, stepWarn.State);
        AssertEqual(GovernorAction.WouldStepDownToWarning, stepWarn.IntendedAction);

        // Hold another 30s below -> steps down Warning -> Normal
        GovernorEvaluation stepNorm = stepWarn;
        for (int s = 64; s <= 98; s++)
        {
            stepNorm = EvalAt(gov, t0, s, 64 + (s % 2), 59 + (s % 2), 10.0);
            if (stepNorm.State == GovernorState.Normal) break;
        }
        AssertEqual(GovernorState.Normal, stepNorm.State);
        AssertEqual(GovernorAction.WouldReleaseToNormal, stepNorm.IntendedAction);
    }

    private static void Governor_DetectsMissingReadFaultAndRecovers()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        EvalAt(gov, t0, 0, 58, 48, 5.0);
        // Missing starts at t=1; at t=5 (4s missing) -> not yet faulted
        EvalAt(gov, t0, 1, null, 48, 5.0);
        GovernorEvaluation ev5 = EvalAt(gov, t0, 5, null, 48, 5.0);
        AssertEqual(GovernorState.Normal, ev5.State);

        // At t=6 (5s missing) -> SensorFault + WouldRestoreFirmware
        GovernorEvaluation ev6 = EvalAt(gov, t0, 6, null, 48, 5.0);
        AssertEqual(GovernorState.SensorFault, ev6.State);
        AssertEqual(GovernorAction.WouldRestoreFirmware, ev6.IntendedAction);

        // Valid reads return -> recovers cleanly to Normal
        GovernorEvaluation rec = EvalAt(gov, t0, 7, 59, 49, 5.0);
        AssertEqual(GovernorState.Normal, rec.State);
    }

    private static void Governor_DetectsStuckSensorUnderActiveLoad()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        GovernorEvaluation last = EvalAt(gov, t0, 0, 72, 60, 40.0);
        for (int s = 1; s <= 31; s++)
        {
            // Both CPU and GPU frozen under 40W load -> multi-sensor freeze triggers SensorFault at 30s
            last = EvalAt(gov, t0, s, 72, 60, 40.0);
        }
        AssertEqual(GovernorState.SensorFault, last.State);
        AssertEqual(GovernorAction.WouldRestoreFirmware, last.IntendedAction);
        AssertTrue(last.Reason.Contains("stuck", StringComparison.OrdinalIgnoreCase), $"Expected stuck reason, got: {last.Reason}");
    }

    private static void GovernorDecisionLogger_WritesFlushedUtf8Log()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"aorus-gov-test-{Guid.NewGuid():N}.log");
        try
        {
            var cfg = new GovernorConfig();
            var gov = new TemperatureGovernor(cfg);
            var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

            using (var logger = new GovernorDecisionLogger())
            {
                logger.Start(tempFile, cfg);
                EvalAt(gov, t0, 0, 80, 70, 50.0);
                EvalAt(gov, t0, 1, 96, 70, 50.0);
                GovernorEvaluation ev = EvalAt(gov, t0, 2, 96, 70, 50.0);
                logger.WriteIfRelevant(
                    ev,
                    new EcTelemetry { IsAvailable = true, CpuTempC = 96, Fan1Rpm = 3500, Fan2Rpm = 3400 },
                    new GpuTelemetry { IsAvailable = true, TempC = 70, PowerWatts = 50.0 });
                AssertEqual(1, logger.EntryCount);
            }

            byte[] raw = File.ReadAllBytes(tempFile);
            AssertTrue(!(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF), "Unexpected UTF-8 BOM");
            string text = File.ReadAllText(tempFile);
            AssertTrue(text.Contains("LOG-ONLY (NO WRITES)", StringComparison.Ordinal), "Expected LOG-ONLY header");
            AssertTrue(text.Contains("WOULD_CLAMP_POWER", StringComparison.Ordinal), "Expected WOULD_CLAMP_POWER entry");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static void GigabyteWmiWriter_FixedFanDutyValidation()
    {
        foreach (int valid in new[] { 57, 180, 229 })
            AssertEqual((byte)valid, GigabyteWmiWriter.ValidateFixedFanDuty(valid));

        foreach (int invalid in new[] { 0, 56, 230 })
        {
            bool threw = false;
            try
            {
                _ = GigabyteWmiWriter.ValidateFixedFanDuty(invalid);
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            AssertTrue(threw, $"Expected ArgumentOutOfRangeException for duty {invalid}");
        }
    }

    private static void WatchdogProtocol_StateAndHeartbeatRoundtrip()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-wd-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string statePath = Path.Combine(dir, "state.json");
        string hbPath = Path.Combine(dir, "hb.txt");

        try
        {
            var t0 = new DateTime(2026, 12, 13, 16, 0, 0, DateTimeKind.Utc);
            var st = new WatchdogState
            {
                ParentPid = 12345,
                CreatedUtc = t0,
                CleanExit = false,
                BaselineFixedFanStatus = 0,
                BaselineAutoFanStatus = 0,
                BaselineStepFanStatus = 0,
                BaselineNvThermalTarget = 0
            };
            WatchdogProtocol.SaveState(statePath, st);
            WatchdogState? loaded = WatchdogProtocol.LoadState(statePath);
            AssertTrue(loaded != null, "Expected non-null WatchdogState");
            AssertEqual(12345, loaded!.ParentPid);
            AssertEqual(false, loaded.CleanExit);

            WatchdogProtocol.SaveState(statePath, loaded with { CleanExit = true });
            WatchdogState? loadedClean = WatchdogProtocol.LoadState(statePath);
            AssertEqual(true, loadedClean!.CleanExit);

            WatchdogProtocol.TouchHeartbeat(hbPath, t0);
            AssertTrue(!WatchdogProtocol.IsHeartbeatStale(hbPath, t0.AddSeconds(2), 5000), "Expected fresh heartbeat at +2s");
            AssertTrue(WatchdogProtocol.IsHeartbeatStale(hbPath, t0.AddSeconds(6), 5000), "Expected stale heartbeat at +6s");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void WindowsPowerController_CombineCapAndEffectiveCaps()
    {
        AssertEqual(0, WindowsPowerController.CombineCap(0, 0));
        AssertEqual(2000, WindowsPowerController.CombineCap(0, 2000));
        AssertEqual(2800, WindowsPowerController.CombineCap(2800, 0));
        AssertEqual(2000, WindowsPowerController.CombineCap(2800, 2000));
        AssertEqual(1800, WindowsPowerController.CombineCap(1800, 2000));

        var cfg = new CpuCapConfig(); // AC 2800/3600, Batt 2200/2800, Clamp 2000/2400
        CpuFreqCapProfile acNormal = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: true, governorClampActive: false);
        AssertEqual(2800, acNormal.ProcFreqMaxMHz);
        AssertEqual(3600, acNormal.ProcFreqMax1MHz);

        CpuFreqCapProfile dcNormal = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: false, governorClampActive: false);
        AssertEqual(2200, dcNormal.ProcFreqMaxMHz);
        AssertEqual(2800, dcNormal.ProcFreqMax1MHz);

        CpuFreqCapProfile acClamped = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: true, governorClampActive: true);
        AssertEqual(2000, acClamped.ProcFreqMaxMHz);
        AssertEqual(2400, acClamped.ProcFreqMax1MHz);

        // If profile is already stricter than governor clamp, profile wins (stateless min)
        var strictCfg = cfg with { BatteryProfile = new CpuFreqCapProfile(1600, 2200) };
        CpuFreqCapProfile dcStrictClamped = WindowsPowerController.ComputeEffectiveCaps(strictCfg, onAc: false, governorClampActive: true);
        AssertEqual(1600, dcStrictClamped.ProcFreqMaxMHz);
        AssertEqual(2200, dcStrictClamped.ProcFreqMax1MHz);
    }

    private static void PerCoreClockProbe_TopologyMasks()
    {
        AssertEqual(0xFFFFL, PerCoreClockProbe.PcoreAffinityMask);
        AssertEqual(0xFF0000L, PerCoreClockProbe.EcoreAffinityMask);
        for (int i = 0; i < 16; i++)
        {
            AssertTrue(PerCoreClockProbe.IsPcoreLogicalIndex(i), $"Expected {i} to be P-core");
            AssertTrue(!PerCoreClockProbe.IsEcoreLogicalIndex(i), $"Did not expect {i} to be E-core");
        }
        for (int i = 16; i < 24; i++)
        {
            AssertTrue(PerCoreClockProbe.IsEcoreLogicalIndex(i), $"Expected {i} to be E-core");
            AssertTrue(!PerCoreClockProbe.IsPcoreLogicalIndex(i), $"Did not expect {i} to be P-core");
        }
    }

    private static void WindowsPowerController_ParseAndDiffQhExcludingFrequencyCaps()
    {
        const string baseQh = """
            Power Scheme GUID: c0ebc41e-ebb7-43b9-b063-abc1ff879221  (Gaming (3.6GHz Cap))
              Subgroup GUID: 54533251-82be-4824-96c1-47b60b740d00  (Processor power management)
                Power Setting GUID: 75b0ae3f-bce0-45a7-8c89-c9611c25e100  (Maximum processor frequency)
                Current AC Power Setting Index: 0x00000af0
                Current DC Power Setting Index: 0x00000000
                Power Setting GUID: 75b0ae3f-bce0-45a7-8c89-c9611c25e101  (Maximum processor frequency for Processor Power Efficiency Class 1)
                Current AC Power Setting Index: 0x00000e10
                Current DC Power Setting Index: 0x00000000
                Power Setting GUID: be337238-0d82-4146-a960-4f3749d470c7  (Processor performance boost mode)
                Current AC Power Setting Index: 0x00000004
                Current DC Power Setting Index: 0x00000000
              Subgroup GUID: 7516b95f-f776-4464-8c53-06167f40cc99  (Display)
                Power Setting GUID: aded5e82-b909-4619-9949-f5d71dac0bcb  (Display brightness)
                Current AC Power Setting Index: 0x00000028
                Current DC Power Setting Index: 0x00000032
            """;

        const string cloneQh = """
            Power Scheme GUID: 42adf2ea-aca5-4f1e-b47c-9c75b185ea18  (AorusControl)
              Subgroup GUID: 54533251-82be-4824-96c1-47b60b740d00  (Processor power management)
                Power Setting GUID: 75b0ae3f-bce0-45a7-8c89-c9611c25e100  (Maximum processor frequency)
                Current AC Power Setting Index: 0x00000af0
                Current DC Power Setting Index: 0x00000898
                Power Setting GUID: 75b0ae3f-bce0-45a7-8c89-c9611c25e101  (Maximum processor frequency for Processor Power Efficiency Class 1)
                Current AC Power Setting Index: 0x00000e10
                Current DC Power Setting Index: 0x00000af0
                Power Setting GUID: be337238-0d82-4146-a960-4f3749d470c7  (Processor performance boost mode)
                Current AC Power Setting Index: 0x00000000
                Current DC Power Setting Index: 0x00000000
              Subgroup GUID: 7516b95f-f776-4464-8c53-06167f40cc99  (Display)
                Power Setting GUID: aded5e82-b909-4619-9949-f5d71dac0bcb  (Display brightness)
                Current AC Power Setting Index: 0x0000004c
                Current DC Power Setting Index: 0x00000032
            """;

        var baseMap = WindowsPowerController.ParsePowerCfgQhOutput(baseQh);
        var cloneMap = WindowsPowerController.ParsePowerCfgQhOutput(cloneQh);

        IReadOnlyList<PowerSettingDiff> nonFreq = WindowsPowerController.DiffParsedPlans(baseMap, cloneMap, excludeFrequencyCaps: true);
        AssertEqual(2, nonFreq.Count, "Expected exactly 2 non-frequency diffs");
        AssertEqual("Display brightness", nonFreq[0].SettingName);
        AssertEqual("AC", nonFreq[0].PowerSource);
        AssertEqual("0x00000028", nonFreq[0].BaseValueHex);
        AssertEqual("0x0000004c", nonFreq[0].CloneValueHex);
        AssertEqual("Processor performance boost mode", nonFreq[1].SettingName);
        AssertEqual("AC", nonFreq[1].PowerSource);

        IReadOnlyList<PowerSettingDiff> withFreq = WindowsPowerController.DiffParsedPlans(baseMap, cloneMap, excludeFrequencyCaps: false);
        AssertEqual(4, withFreq.Count, "Expected 4 total diffs when frequency caps are included");
    }

    private static void AppSettingsStore_SaveAndLoadRoundtrip()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"aorus-settings-test-{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new CpuCapConfig
            {
                BasePlanName = "Gaming (3.6GHz Cap)",
                AcProfile = new CpuFreqCapProfile(2700, 3500),
                BatteryProfile = new CpuFreqCapProfile(2100, 2600),
                GovernorClamp = new CpuFreqCapProfile(1900, 2300),
                AutoReclaimExternalPlan = true
            };
            AppSettingsStore.Save(cfg, tempFile);

            byte[] raw = File.ReadAllBytes(tempFile);
            AssertTrue(!(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF), "Unexpected UTF-8 BOM");

            CpuCapConfig loaded = AppSettingsStore.Load(tempFile);
            AssertEqual("Gaming (3.6GHz Cap)", loaded.BasePlanName);
            AssertEqual(2700, loaded.AcProfile.ProcFreqMaxMHz);
            AssertEqual(3500, loaded.AcProfile.ProcFreqMax1MHz);
            AssertEqual(2100, loaded.BatteryProfile.ProcFreqMaxMHz);
            AssertEqual(2600, loaded.BatteryProfile.ProcFreqMax1MHz);
            AssertEqual(true, loaded.AutoReclaimExternalPlan);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static void PowerEventDebouncer_Ignores0xAWhenAcUnchanged()
    {
        var deb = new PowerEventDebouncer(acDcCoalesceMs: 1500, wakeCoalesceMs: 2500);
        var t0 = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
        deb.RecordApplied(onAc: true, t0);

        PowerEventDecision d0 = deb.Evaluate(PowerEventKind.PowerStatusChange, currentOnAc: true, t0.AddSeconds(10));
        AssertEqual(false, d0.ShouldApply);
        AssertEqual(false, d0.ShouldProbe);

        PowerEventDecision d1 = deb.Evaluate(PowerEventKind.PowerStatusChange, currentOnAc: false, t0.AddSeconds(11));
        AssertEqual(true, d1.ShouldApply);
        AssertEqual(true, d1.ShouldProbe);
    }

    private static void PowerEventDebouncer_DeduplicatesDualAcDcSignals()
    {
        var deb = new PowerEventDebouncer(acDcCoalesceMs: 1500, wakeCoalesceMs: 2500);
        var t0 = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
        deb.RecordApplied(onAc: false, t0);

        // First AC signal arrives via WM_POWERBROADCAST(0xA)
        PowerEventDecision first = deb.Evaluate(PowerEventKind.PowerStatusChange, currentOnAc: true, t0.AddSeconds(5));
        AssertEqual(true, first.ShouldApply);
        deb.RecordApplied(onAc: true, t0.AddSeconds(5));

        // 45ms later PowerSetting_ACDC arrives for same AC state -> coalesced
        PowerEventDecision dup = deb.Evaluate(PowerEventKind.AcDcChange, currentOnAc: true, t0.AddSeconds(5).AddMilliseconds(45));
        AssertEqual(false, dup.ShouldApply);
        AssertEqual(false, dup.ShouldProbe);
    }

    private static void PowerEventDebouncer_CoalescesWakeBurstIntoSingleReapply()
    {
        var deb = new PowerEventDebouncer(acDcCoalesceMs: 1500, wakeCoalesceMs: 2500);
        var t0 = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
        deb.RecordApplied(onAc: true, t0);

        // Burst of 4 S0 wake signals within 1.3s
        PowerEventDecision w1 = deb.Evaluate(PowerEventKind.WakeResume, true, t0.AddSeconds(10));
        deb.RecordApplied(true, t0.AddSeconds(10).AddMilliseconds(50));
        PowerEventDecision w2 = deb.Evaluate(PowerEventKind.WakeResume, true, t0.AddSeconds(10).AddMilliseconds(100));
        PowerEventDecision w3 = deb.Evaluate(PowerEventKind.WakeResume, true, t0.AddSeconds(10).AddMilliseconds(220));
        PowerEventDecision w4 = deb.Evaluate(PowerEventKind.WakeResume, true, t0.AddSeconds(11).AddMilliseconds(300));

        AssertEqual(true, w1.ShouldApply);
        AssertEqual(true, w1.ShouldProbe);
        AssertEqual(false, w2.ShouldApply);
        AssertEqual(false, w3.ShouldApply);
        AssertEqual(false, w4.ShouldApply);

        // Later separate wake after coalesce window runs again
        PowerEventDecision laterWake = deb.Evaluate(PowerEventKind.WakeResume, true, t0.AddSeconds(20));
        AssertEqual(true, laterWake.ShouldApply);
    }

    private static void GpuClockController_ParsesSupportedClocksAndValidatesRange()
    {
        const string sample = """
            Attached GPUs : 1
            GPU 00000000:01:00.0
                Supported Clocks
                    Memory : 8001 MHz
                        Graphics : 3105 MHz
                        Graphics : 600 MHz
                        Graphics : 210 MHz
                    Memory : 405 MHz
                        Graphics : 600 MHz
                        Graphics : 210 MHz
            """;

        SupportedClocksInfo info = GpuClockController.ParseSupportedClocks(sample);
        AssertEqual(true, info.Success);
        AssertEqual(210, info.MinGraphicsMHz);
        AssertEqual(3105, info.MaxGraphicsMHz);
        AssertEqual(3, info.GraphicsClockCount);
        AssertEqual(2, info.MemoryTiersMHz.Count);
        AssertEqual(405, info.MemoryTiersMHz[0]);
        AssertEqual(8001, info.MemoryTiersMHz[1]);

        GpuClockController.ValidateLockRange(210, 600);
        foreach (var (min, max) in new[] { (150, 600), (600, 500), (210, 3500) })
        {
            bool threw = false;
            try { GpuClockController.ValidateLockRange(min, max); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            AssertTrue(threw, $"Expected out-of-range exception for {min}..{max}");
        }
    }

    private static void GpuClockController_ParsesCsvStatusAndMarkerRoundtrip()
    {
        GpuClockStatus st = GpuClockController.ParseQueryCsv("600, 600, 6001, 3105, P0, 44, 15.20, 95.00, 120.00", appClocksActive: true);
        AssertEqual(true, st.Success);
        AssertEqual(600, st.CurrentSmMHz);
        AssertEqual(600, st.CurrentGraphicsMHz);
        AssertEqual(6001, st.CurrentMemoryMHz);
        AssertEqual(3105, st.MaxSmMHz);
        AssertEqual("P0", st.PState);
        AssertEqual(44, st.TempC);
        AssertEqual(95.0, st.PowerLimitW);
        AssertEqual(120.0, st.EnforcedPowerLimitW);
        AssertEqual(true, st.AppClocksSettingActive);

        GpuClockStatus na = GpuClockController.ParseQueryCsv("210, 210, 405, 3105, P8, 41, [N/A], [N/A], 120.00", appClocksActive: false);
        AssertEqual(true, na.Success);
        AssertEqual(null, na.PowerWatts);
        AssertEqual(null, na.PowerLimitW);
        AssertEqual(120.0, na.EnforcedPowerLimitW);

        string markerPath = Path.Combine(Path.GetTempPath(), $"aorus-gpu-marker-{Guid.NewGuid():N}.marker");
        try
        {
            var marker = new GpuLockMarker(99999, new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc), 210, 600, 120);
            GpuClockController.SaveMarker(markerPath, marker);
            GpuLockMarker? loaded = GpuClockController.LoadMarker(markerPath);
            AssertTrue(loaded != null, "Expected marker loaded");
            AssertEqual(99999, loaded!.Pid);
            AssertEqual(210, loaded.MinMHz);
            AssertEqual(600, loaded.MaxMHz);
            AssertEqual(120, loaded.OriginalPowerLimitWatts);

            GpuClockController.DeleteMarker(markerPath);
            AssertEqual(false, File.Exists(markerPath));
        }
        finally
        {
            GpuClockController.DeleteMarker(markerPath);
        }
    }

    private static void TelemetrySanity_FiltersImpossiblePowerAndZeroGpuSleep()
    {
        AssertEqual(118.5, TelemetrySanity.SanitizeGpuPowerWatts(118.5, out double? okRej));
        AssertEqual(null, okRej);

        AssertEqual(null, TelemetrySanity.SanitizeGpuPowerWatts(590.0, out double? highRej));
        AssertEqual(590.0, highRej);

        AssertEqual(null, TelemetrySanity.SanitizeGpuPowerWatts(-1.0, out double? negRej));
        AssertEqual(-1.0, negRej);

        AssertEqual(null, TelemetrySanity.SanitizeGpuPowerWatts(double.NaN, out double? nanRej));
        AssertTrue(nanRej.HasValue && double.IsNaN(nanRej.Value), "Expected NaN rejected");

        AssertEqual(null, TelemetrySanity.SanitizeEcGpuTempC(0, out bool sleepZero));
        AssertEqual(true, sleepZero);

        AssertEqual(45, TelemetrySanity.SanitizeEcGpuTempC(45, out bool awakeZero));
        AssertEqual(false, awakeZero);
    }

    private static void Governor_Ignores590WPowerTransientForActiveStuckCheck()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
        GovernorEvaluation? last = null;
        for (int s = 0; s <= 40; s++)
        {
            double power = s >= 5 ? 590.0 : 12.0; // bogus 590W transient >= 20W threshold if unfiltered
            last = gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 52, GpuTempC = 45 },
                new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = power },
                onAcPower: true);
            AssertEqual(GovernorState.Normal, last.State);
        }

        AssertTrue(last != null && last.PowerOutlierRejected, "Expected PowerOutlierRejected=true on 590W transient");
    }

    private static void Governor_TreatsSleepingGpuAsUnavailableWithoutFaultAndGovernsCpu()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);

        // 150s on battery with steady CPU 50C and sleeping GPU (raw 0 -> null, and GpuTempSleeping=true):
        // must NOT trigger missing-read fault (5s), active stuck fault (30s), or idle-freeze fault (120s).
        for (int s = 0; s <= 150; s++)
        {
            EcTelemetry ec = s % 2 == 0
                ? new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 0 }
                : new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = null, GpuTempSleeping = true };

            GovernorEvaluation ev = gov.Evaluate(
                t0.AddSeconds(s),
                ec,
                new GpuTelemetry { IsAvailable = false, Error = "dGPU asleep" },
                onAcPower: false);

            AssertEqual(GovernorState.Normal, ev.State);
            AssertEqual(true, ev.GpuAsleep);
            AssertEqual(false, ev.OnAcPower);
            AssertEqual("Battery", ev.PowerSourceLabel);
        }

        // While GPU remains asleep, CPU rising past 87C still triggers Warning
        GovernorEvaluation warnEv = gov.Evaluate(
            t0.AddSeconds(151),
            new EcTelemetry { IsAvailable = true, CpuTempC = 89, GpuTempC = null, GpuTempSleeping = true },
            new GpuTelemetry { IsAvailable = false },
            onAcPower: false);
        AssertEqual(GovernorState.Normal, warnEv.State); // 1st sample, median still 50/89
        warnEv = gov.Evaluate(
            t0.AddSeconds(152),
            new EcTelemetry { IsAvailable = true, CpuTempC = 89, GpuTempC = null, GpuTempSleeping = true },
            new GpuTelemetry { IsAvailable = false },
            onAcPower: false);
        AssertEqual(GovernorState.Warning, warnEv.State);
        AssertEqual(true, warnEv.GpuAsleep);
    }

    private static void Governor_StillFaultsOnMissingGpuWhenAwakeOnAc()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);

        gov.Evaluate(t0, new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 50 }, new GpuTelemetry { IsAvailable = true, TempC = 50 }, onAcPower: true);
        for (int s = 1; s <= 6; s++)
        {
            GovernorEvaluation ev = gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = null, GpuTempSleeping = false },
                new GpuTelemetry { IsAvailable = false },
                onAcPower: true);
            if (s < 6)
                AssertEqual(GovernorState.Normal, ev.State);
            else
                AssertEqual(GovernorState.SensorFault, ev.State);
        }
    }

    private static void Governor_PropagatesAcBatteryStateToEvalAndLogger()
    {
        var cfg = new GovernorConfig();
        var gov = new TemperatureGovernor(cfg);
        var t0 = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
        string tempFile = Path.Combine(Path.GetTempPath(), $"aorus-gov-pwr-{Guid.NewGuid():N}.log");
        try
        {
            using (var logger = new GovernorDecisionLogger())
            {
                logger.Start(tempFile, cfg);
                gov.Evaluate(t0, new EcTelemetry { IsAvailable = true, CpuTempC = 80, GpuTempC = 60 }, new GpuTelemetry { IsAvailable = true, TempC = 60 }, onAcPower: false);
                gov.Evaluate(t0.AddSeconds(1), new EcTelemetry { IsAvailable = true, CpuTempC = 96, GpuTempC = 60 }, new GpuTelemetry { IsAvailable = true, TempC = 60 }, onAcPower: false);
                GovernorEvaluation ev = gov.Evaluate(t0.AddSeconds(2), new EcTelemetry { IsAvailable = true, CpuTempC = 96, GpuTempC = 60 }, new GpuTelemetry { IsAvailable = true, TempC = 60 }, onAcPower: false);
                AssertEqual(GovernorState.Clamp, ev.State);
                AssertEqual(false, ev.OnAcPower);
                AssertEqual("Battery", ev.PowerSourceLabel);
                logger.WriteIfRelevant(ev, new EcTelemetry { IsAvailable = true, CpuTempC = 96 }, new GpuTelemetry { IsAvailable = true, TempC = 60, PowerWatts = 45.0 });
            }

            string logText = File.ReadAllText(tempFile);
            AssertTrue(logText.Contains("Pwr=Battery", StringComparison.Ordinal), "Expected Pwr=Battery in governor log");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static void HwinfoSharedMemoryReader_MatchesExpectedSensorLabelsAndThrottleFlags()
    {
        var readings = new List<HwinfoRawReading>
        {
            new(1, "CPU Package", "°C", 74.2),
            new(1, "Core Max", "°C", 76.0),
            new(5, "CPU Package Power", "W", 58.4),
            new(1, "GPU Hot Spot Temperature", "°C", 81.5),
            new(5, "Charge Rate", "W", -12.4),
            new(8, "Core Thermal Throttling", "Yes/No", 0.0),
            new(8, "Package/Ring Thermal Throttling", "Yes/No", 1.0),
            new(8, "PROCHOT", "Yes/No", 1.0),
            new(8, "Core Power Limit Exceeded", "Yes/No", 0.0)
        };

        HwinfoTelemetry hw = HwinfoSharedMemoryReader.MatchReadings(readings);
        AssertEqual(true, hw.IsAvailable);
        AssertEqual(74.2, hw.CpuPackageTempC);
        AssertEqual(76.0, hw.CoreMaxTempC);
        AssertEqual(58.4, hw.CpuPackagePowerW);
        AssertEqual(81.5, hw.GpuHotspotTempC);
        AssertEqual(-12.4, hw.BatteryChargeRateW);
        AssertEqual(false, hw.CoreThermalThrottling);
        AssertEqual(true, hw.PackageThermalThrottling);
        AssertEqual(true, hw.ProchotActive);
        AssertTrue(hw.ThrottleSummary.Contains("PkgThermThrot", StringComparison.Ordinal), "Expected PkgThermThrot flag");
        AssertTrue(hw.ThrottleSummary.Contains("PROCHOT", StringComparison.Ordinal), "Expected PROCHOT flag");
    }

    private static void CrashRecoveryInspector_IgnoresFastStartupAndParsesLastCsvRows()
    {
        AssertEqual(false, CrashRecoveryInspector.IsRealUncleanShutdown(sleepInProgress: 6, bootAppStatus: 3221225684));
        AssertEqual(false, CrashRecoveryInspector.IsRealUncleanShutdown(sleepInProgress: 6, bootAppStatus: 0));
        AssertEqual(true, CrashRecoveryInspector.IsRealUncleanShutdown(sleepInProgress: 0, bootAppStatus: 0));

        string tempCsv = Path.Combine(Path.GetTempPath(), $"aorus-crash-test-{Guid.NewGuid():N}.csv");
        try
        {
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tempCsv, trackSessionMarker: false);
                for (int i = 0; i < 4; i++)
                {
                    logger.Write(new TelemetrySnapshot
                    {
                        TimestampUtc = new DateTime(2026, 12, 14, 1, 0, i, DateTimeKind.Utc),
                        TimestampLocal = new DateTime(2026, 12, 14, 6, 0, i),
                        Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 70 + i, Fan1Rpm = 4200, Fan2Rpm = 4100 },
                        Gpu = new GpuTelemetry { IsAvailable = true, TempC = 65 + i, PowerWatts = 90.0 + i },
                        Power = new PowerPlanTelemetry { OnAcPower = true, BatteryRateWatts = -8.5 },
                        Hwinfo = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 71 + i, CpuPackagePowerW = 45.0, GpuHotspotTempC = 74 + i, ThrottleSummary = "PROCHOT" }
                    });
                }
            }

            IReadOnlyList<string> tail = CrashRecoveryInspector.ParseLastCsvRows(tempCsv, maxRows: 2);
            AssertEqual(2, tail.Count);
            AssertTrue(tail[0].Contains("CPU=72C", StringComparison.Ordinal), "Expected row 2 CPU temp");
            AssertTrue(tail[1].Contains("Hot 77", StringComparison.Ordinal), "Expected hotspot in last row");
            AssertTrue(tail[1].Contains("Flags=PROCHOT", StringComparison.Ordinal), "Expected PROCHOT flag");
        }
        finally
        {
            if (File.Exists(tempCsv)) File.Delete(tempCsv);
        }
    }

    private static void SessionAnalyzer_ComputesPeaksTimeAboveThresholdsAcDrainAndPredictorTimings()
    {
        string tempCsv = Path.Combine(Path.GetTempPath(), $"aorus-stage4-test-{Guid.NewGuid():N}.csv");
        try
        {
            var t0 = new DateTime(2026, 12, 14, 1, 0, 0);
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tempCsv, trackSessionMarker: false);
                // 0..1s: normal, game start mark
                WriteSyntheticRow(logger, t0.AddSeconds(0), cpu: 68, gpu: 60, rateW: 0.0, govState: "Normal", govAction: "None", mark: "game start");
                WriteSyntheticRow(logger, t0.AddSeconds(1), cpu: 72, gpu: 62, rateW: 0.0, govState: "Normal", govAction: "None");
                // 2s: early predictor WouldRampFans while temps stay < 87/80 over next 20s
                WriteSyntheticRow(logger, t0.AddSeconds(2), cpu: 74, gpu: 63, rateW: 0.0, govState: "Warning", govAction: "WouldRampFans", cpuSlope: 1.5);
                for (int s = 3; s <= 24; s++)
                    WriteSyntheticRow(logger, t0.AddSeconds(s), cpu: 76, gpu: 65, rateW: -14.0, govState: "Warning", govAction: "None");
                // 25s: AC drain above continues; on-time Warning (>87C) then step into Clamp after 8s
                WriteSyntheticRow(logger, t0.AddSeconds(25), cpu: 88, gpu: 74, rateW: -14.0, govState: "Warning", govAction: "WouldRampFans", cpuSlope: 0.9, mark: "stutter");
                for (int s = 26; s <= 32; s++)
                    WriteSyntheticRow(logger, t0.AddSeconds(s), cpu: 90, gpu: 76, rateW: 0.0, govState: "Warning", govAction: "None");
                // 33s: Clamp (>95C), >= 5s after 25s Warning -> on-time lead
                WriteSyntheticRow(logger, t0.AddSeconds(33), cpu: 96, gpu: 83, rateW: 0.0, govState: "Clamp", govAction: "WouldClampPower", cpuSlope: 0.9);
            }

            SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(tempCsv);
            AssertEqual(34, rep.RowCount);
            AssertEqual(96.0, rep.EcCpuTempC.Max);
            AssertEqual(83.0, rep.GpuTempC.Max);
            AssertTrue(rep.BatteryDrainOnAcSeconds >= 20.0, $"Expected >=20s AC drain, got {rep.BatteryDrainOnAcSeconds}");
            AssertEqual(-14.0, rep.MinBatteryRateOnAcWatts);
            AssertTrue(rep.CpuTimeAboveWarnSec >= 8.0, "Expected >=8s CPU > 87C");
            AssertTrue(rep.CpuTimeAboveClampSec >= 1.0, "Expected >=1s CPU > 95C");
            AssertTrue(rep.GpuTimeAboveAlarmSec >= 1.0, "Expected >=1s GPU >= 82C");
            AssertEqual(2, rep.WouldWarnCount);
            AssertEqual(1, rep.WouldClampCount);
            AssertEqual(1, rep.EarlyPredictorCount);
            AssertEqual(1, rep.OnTimePredictorCount);
            AssertEqual(2, rep.Marks.Count);
            AssertEqual("game start", rep.Marks[0].Tag);
            AssertEqual("stutter", rep.Marks[1].Tag);
            AssertTrue(rep.ThresholdProposals.Any(p => p.Contains("AC Battery Drain", StringComparison.Ordinal)), "Expected AC drain proposal");
        }
        finally
        {
            if (File.Exists(tempCsv)) File.Delete(tempCsv);
        }
    }

    private static void NvmlReader_FormatThrottleMask_DecodesStandardAndExtendedBits()
    {
        AssertEqual("None", NvmlReader.FormatThrottleMask(0));
        AssertEqual("BoardLimit", NvmlReader.FormatThrottleMask(0x200));
        AssertEqual("Reliability", NvmlReader.FormatThrottleMask(0x400));
        AssertEqual("SwPowerCap|Reliability", NvmlReader.FormatThrottleMask(0x404));
        AssertEqual("SwThermal|DisplayClock|BoardLimit|0x800", NvmlReader.FormatThrottleMask(0xB20));
    }

    private static void Governor_SuppressesColdStartSlopeWarningBelowArmFloorAndSingleTickBounce()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

        // Part A: Cold-start ramp: GPU heats +2.0 C/s from 46C -> 64C (below 70C arm floor) -> must stay Normal
        for (int s = 0; s <= 9; s++)
        {
            GovernorEvaluation ev = EvalAt(gov, t0, s, 58 + (s % 2), 46 + 2 * s, 90.0);
            AssertEqual(GovernorState.Normal, ev.State);
            AssertEqual(GovernorAction.None, ev.IntendedAction);
        }

        // Part B: 1-tick borderline slope hit at 70C that immediately flattens does NOT warn due to 2-sample confirmation
        var govBounce = new TemperatureGovernor();
        int[] rampThenFlat = [60, 62, 63, 64, 66, 68, 69, 71, 72, 71, 71, 71];
        for (int s = 0; s < rampThenFlat.Length; s++)
        {
            GovernorEvaluation ev = EvalAt(govBounce, t0, s, 68, rampThenFlat[s], 85.0);
            AssertEqual(GovernorState.Normal, ev.State);
        }
    }

    private static void Governor_ResetsStepDownTimerOnWarningEntry()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

        // Stay cool in Normal for 200 seconds (CPU ~65, GPU ~60)
        for (int s = 0; s < 200; s++)
            EvalAt(gov, t0, s, 65 + (s % 2), 60 + (s % 2), 30.0);

        // Trigger Warning via predictive climb on GPU >= 70C (+2C/s)
        for (int s = 200; s <= 207; s++)
            EvalAt(gov, t0, s, 70, Math.Min(78, 66 + 2 * (s - 200)), 95.0);

        AssertEqual(GovernorState.Warning, gov.State);

        // Drop right after Warning: must NOT bounce back to Normal after 1s; requires fresh 30s hold
        GovernorEvaluation s1After = EvalAt(gov, t0, 208, 70, 70, 25.0);
        GovernorEvaluation s2After = EvalAt(gov, t0, 209, 69, 68, 25.0);
        AssertEqual(GovernorState.Warning, s1After.State);
        AssertEqual(GovernorState.Warning, s2After.State);
    }

    private static void Governor_DoesNotFalseFaultOnSingleSensorEcoPlateauWhenCrossChecksMove()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 15, 1, 28, 0, DateTimeKind.Utc);

        // Mirror Eco saturation: CPU frozen at integer 76C for 60s while GPU/RPM/HWiNFO power oscillate normally
        for (int s = 0; s <= 60; s++)
        {
            GovernorEvaluation ev = gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = 74 + (s % 3), Fan1Rpm = 3340 + (s % 15), Fan2Rpm = 3175 + (s % 12) },
                new GpuTelemetry { IsAvailable = true, TempC = 72 + (s % 3), PowerWatts = 70.0 + (s % 6) },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 75.5 + (s % 2) * 0.5, CpuPackagePowerW = 29.0 + (s % 4) * 0.6 });

            AssertEqual(GovernorState.Normal, ev.State);
        }
    }

    private static void Governor_FaultsOnMultiSensorFreezeOrHwinfoDivergenceOrLongPlateau()
    {
        // Case A: CPU frozen at 76C while HWiNFO Pkg diverges to 89C (>= 8C delta) -> SensorFault at 30s
        var govDiv = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 15, 1, 30, 0, DateTimeKind.Utc);
        GovernorEvaluation divEval = govDiv.Evaluate(
            t0,
            new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = 72, Fan1Rpm = 3340, Fan2Rpm = 3180 },
            new GpuTelemetry { IsAvailable = true, TempC = 72, PowerWatts = 70.0 },
            onAcPower: true,
            hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 76.0, CpuPackagePowerW = 45.0 });

        for (int s = 1; s <= 31; s++)
        {
            divEval = govDiv.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = 72 + (s % 2), Fan1Rpm = 3340 + s, Fan2Rpm = 3180 + s },
                new GpuTelemetry { IsAvailable = true, TempC = 72 + (s % 2), PowerWatts = 70.0 + (s % 3) },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 89.0 + (s % 2) * 0.3, CpuPackagePowerW = 45.0 + (s % 3) });
        }
        AssertEqual(GovernorState.SensorFault, divEval.State);
        AssertTrue(divEval.Reason.Contains("HWiNFO Pkg", StringComparison.Ordinal), $"Expected divergence reason, got: {divEval.Reason}");

        // Case B: Long single-sensor GPU plateau (> 180s) -> eventually faults
        var govPlat = new TemperatureGovernor();
        GovernorEvaluation platEval = govPlat.Evaluate(
            t0,
            new EcTelemetry { IsAvailable = true, CpuTempC = 75, GpuTempC = 74, Fan1Rpm = 3300, Fan2Rpm = 3100 },
            new GpuTelemetry { IsAvailable = true, TempC = 74, PowerWatts = 70.0 },
            onAcPower: true);
        for (int s = 1; s <= 185; s++)
        {
            platEval = govPlat.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 75 + (s % 2), GpuTempC = 74, Fan1Rpm = 3300 + (s % 10), Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 74, PowerWatts = 70.0 + (s % 4) },
                onAcPower: true);
        }
        AssertEqual(GovernorState.SensorFault, platEval.State);
    }

    private static void Governor_UsesHigherOfEcAndNvmlGpuTempForThresholds()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 15, 1, 0, 0, DateTimeKind.Utc);

        // NVML reads 77C (below 80C warn), EC reads 81C (above 80C warn) -> higher (81C) triggers Warning
        for (int s = 0; s <= 2; s++)
        {
            gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 81 },
                new GpuTelemetry { IsAvailable = true, TempC = 77, PowerWatts = 90.0 },
                onAcPower: true);
        }
        AssertEqual(GovernorState.Warning, gov.State);
        AssertEqual(81, gov.LastEvaluation!.Gpu.RawTempC);
    }

    private static void HwinfoSharedMemoryReader_CapturesVrmBoardEcSsdAuxTempsAndExcludesPerCore()
    {
        var readings = new List<HwinfoRawReading>
        {
            new(1, "CPU Package", "°C", 75.0, "Intel Core i7-14650HX: DTS"),
            new(1, "Core Max", "°C", 76.0, "Intel Core i7-14650HX: DTS"),
            new(1, "Core #0", "°C", 74.0, "Intel Core i7-14650HX: DTS"),
            new(1, "Core #0 Distance to TjMAX", "°C", 26.0, "Intel Core i7-14650HX: DTS"),
            new(1, "GPU Temperature", "°C", 72.0, "NVIDIA GeForce RTX 4070 Laptop GPU"),
            new(1, "GPU Hot Spot Temperature", "°C", 81.5, "NVIDIA GeForce RTX 4070 Laptop GPU"),
            new(1, "VR MOS", "°C", 68.4, "GIGABYTE AORUS 16X ASG (ITE IT8696E)"),
            new(1, "System 1", "°C", 54.0, "ACPI\\ThermalZone\\TZ01"),
            new(1, "Drive Temperature", "°C", 49.2, "S.M.A.R.T. NVMe WD_BLACK SN850X"),
            new(1, "Drive Temperature 2", "°C", 58.1, "S.M.A.R.T. NVMe WD_BLACK SN850X"),
            new(1, "PCIe VRM, Temp", "°C", 61.3, "GIGABYTE: EC")
        };

        HwinfoTelemetry hw = HwinfoSharedMemoryReader.MatchReadings(readings);
        AssertEqual(true, hw.IsAvailable);
        AssertEqual(75.0, hw.CpuPackageTempC);
        AssertEqual(81.5, hw.GpuHotspotTempC);
        AssertEqual(5, hw.AuxTempsC.Count);
        AssertTrue(!hw.AuxTempsC.Keys.Any(k => k.Contains("Core #0", StringComparison.Ordinal)), "Per-core temps should be excluded");
        AssertTrue(hw.AuxTempsSummary.Contains("VR MOS=68.4", StringComparison.Ordinal), $"Expected VR MOS in {hw.AuxTempsSummary}");
        AssertTrue(hw.AuxTempsSummary.Contains("Drive Temperature=49.2", StringComparison.Ordinal), "Expected SSD temp 1");
        AssertTrue(hw.AuxTempsSummary.Contains("Drive Temperature 2=58.1", StringComparison.Ordinal), "Expected SSD controller/temp 2");
        AssertTrue(!hw.AuxTempsC.Keys.Any(k => k.Contains(',', StringComparison.Ordinal)), "Aux keys must be CSV-safe");
    }

    private static void CompanionProcessDetector_MatchesExactAppsAndIgnoresIntelIgcc()
    {
        CompanionAppsStatus falseGcc = CompanionProcessDetector.DetectFromProcessNames([
            "OneApp.IGCC.WinService",
            "OneApp.IGCC.WinService.LACE",
            "explorer",
            "HWiNFO64"
        ]);
        AssertEqual(false, falseGcc.GccRunning);
        AssertEqual(false, falseGcc.AutoPowerPlanRunning);
        AssertEqual(false, falseGcc.AfterburnerRunning);

        CompanionAppsStatus allOn = CompanionProcessDetector.DetectFromProcessNames([
            "GCC",
            "AutoPowerPlan.exe",
            "MSIAfterburner"
        ]);
        AssertEqual(true, allOn.GccRunning);
        AssertEqual(true, allOn.AutoPowerPlanRunning);
        AssertEqual(true, allOn.AfterburnerRunning);
        AssertEqual("GCC=1;AutoPowerPlan=1;Afterburner=1", allOn.FormatSummary());

        CompanionAppsStatus? parsed = CompanionAppsStatus.ParseSummary("GCC=1;AutoPowerPlan=0;Afterburner=1");
        AssertTrue(parsed != null, "Expected parsed CompanionAppsStatus");
        AssertEqual(true, parsed!.GccRunning);
        AssertEqual(false, parsed.AutoPowerPlanRunning);
        AssertEqual(true, parsed.AfterburnerRunning);
    }

    private static void SessionAnalyzer_SeparatesPowerLimitFromThermalThrottleAndReplaysGovernor()
    {
        string tempCsv = Path.Combine(Path.GetTempPath(), $"aorus-replay-test-{Guid.NewGuid():N}.csv");
        try
        {
            var t0 = new DateTime(2026, 12, 15, 14, 0, 0);
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tempCsv, trackSessionMarker: false);
                // 45s Eco saturation run: PwrLimExceeded active, CPU steady at 76C while GPU/RPM/HWiNFO power vary,
                // cold-start GPU ramp 48->66C in first 10s (below 70C arm floor), then saturates 68-70C.
                // Pretend legacy logger wrote bogus SensorFault + WouldRampFans rows.
                for (int s = 0; s < 45; s++)
                {
                    int ecGpu = s < 10 ? 48 + s * 2 : 68 + (s % 3);
                    logger.Write(new TelemetrySnapshot
                    {
                        TimestampUtc = t0.AddSeconds(s).ToUniversalTime(),
                        TimestampLocal = t0.AddSeconds(s),
                        Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = ecGpu, Fan1Rpm = 3340 + (s % 10), Fan2Rpm = 3175 + (s % 8) },
                        Gpu = new GpuTelemetry { IsAvailable = true, TempC = ecGpu - 2, PowerWatts = 70.0 + (s % 5), EnforcedPowerLimitWatts = 95.0, ThrottleReasonsSummary = "Reliability" },
                        Power = new PowerPlanTelemetry { OnAcPower = true, BatteryRateWatts = 0.0 },
                        CpuClocks = new CpuClockTelemetry { IsAvailable = true, PcoreMaxMHz = 1900, EcoreMaxMHz = 2100 },
                        Hwinfo = new HwinfoTelemetry
                        {
                            IsAvailable = true,
                            CpuPackageTempC = 75.5 + (s % 2) * 0.5,
                            CoreMaxTempC = 76.0,
                            CpuPackagePowerW = 29.0 + (s % 4) * 0.5,
                            GpuHotspotTempC = ecGpu + 6.0,
                            ThrottleSummary = "PwrLimExceeded",
                            AuxTempsSummary = $"Board: VR MOS={62.0 + (s % 3):F1};SSD: Drive Temperature=48.5"
                        },
                        CompanionApps = new CompanionAppsStatus(true, true, false),
                        Governor = new GovernorEvaluation
                        {
                            State = s >= 35 ? GovernorState.SensorFault : GovernorState.Warning,
                            IntendedAction = s == 5 ? GovernorAction.WouldRampFans : (s == 35 ? GovernorAction.WouldRestoreFirmware : GovernorAction.None),
                            Cpu = new ChannelTrend(76, 76, 0.0, 76.0, 10),
                            Gpu = new ChannelTrend(ecGpu, ecGpu, 1.5, 92.0, 10),
                            OnAcPower = true
                        }
                    });
                }
            }

            SessionSummaryReport recorded = SessionAnalyzer.AnalyzeCsv(tempCsv, new GovernorConfig(), replayGovernor: false);
            AssertEqual(false, recorded.IsGovernorReplay);
            AssertEqual(0, recorded.HwinfoThermalThrottleHitCount);
            AssertEqual(45, recorded.HwinfoPowerLimitHitCount);
            AssertEqual(1, recorded.WouldWarnCount);
            AssertEqual(1, recorded.SensorFaultCount);
            AssertTrue(!recorded.ThresholdProposals.Any(p => p.Contains("Hardware Thermal Throttling", StringComparison.Ordinal)), "PwrLimExceeded must not trigger thermal throttle proposal");
            AssertTrue(recorded.HwinfoAuxTempStats.ContainsKey("Board: VR MOS"), "Expected aux VRM stats");
            AssertTrue(recorded.CompanionApps != null && recorded.CompanionApps.GccStatus.Contains("Running", StringComparison.Ordinal), "Expected GCC running status");

            SessionSummaryReport replayed = SessionAnalyzer.AnalyzeCsv(tempCsv, new GovernorConfig(), replayGovernor: true);
            AssertEqual(true, replayed.IsGovernorReplay);
            AssertEqual(0, replayed.WouldWarnCount);
            AssertEqual(0, replayed.WouldClampCount);
            AssertEqual(0, replayed.SensorFaultCount);
        }
        finally
        {
            if (File.Exists(tempCsv)) File.Delete(tempCsv);
        }
    }

    private static void WriteSyntheticRow(
        CsvTelemetryLogger logger,
        DateTime localTs,
        int cpu,
        int gpu,
        double rateW,
        string govState,
        string govAction,
        double cpuSlope = 0.0,
        string? mark = null)
    {
        var gState = Enum.Parse<GovernorState>(govState);
        var gAct = Enum.Parse<GovernorAction>(govAction);
        logger.Write(new TelemetrySnapshot
        {
            TimestampUtc = localTs.ToUniversalTime(),
            TimestampLocal = localTs,
            Ec = new EcTelemetry { IsAvailable = true, CpuTempC = cpu, Fan1Rpm = 5000, Fan2Rpm = 4900 },
            Gpu = new GpuTelemetry { IsAvailable = true, TempC = gpu, PowerWatts = 110.0, EnforcedPowerLimitWatts = 120.0 },
            Power = new PowerPlanTelemetry { OnAcPower = true, BatteryRateWatts = rateW },
            CpuClocks = new CpuClockTelemetry { IsAvailable = true, PcoreMaxMHz = 3600, EcoreMaxMHz = 2800 },
            Hwinfo = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = cpu, CoreMaxTempC = cpu + 1, CpuPackagePowerW = 55.0, GpuHotspotTempC = gpu + 9, ThrottleSummary = "None" },
            EventMark = mark,
            Governor = new GovernorEvaluation
            {
                State = gState,
                IntendedAction = gAct,
                Cpu = new ChannelTrend(cpu, cpu, cpuSlope, cpu + cpuSlope * 15, 10),
                Gpu = new ChannelTrend(gpu, gpu, 0.0, gpu, 10),
                OnAcPower = true
            }
        });
    }
}
