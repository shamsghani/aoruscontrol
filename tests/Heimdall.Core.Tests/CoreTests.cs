using System.Security.AccessControl;
using System.Security.Principal;
using Heimdall.Core.Hardware;
using Heimdall.Core.Models;
using Heimdall.Core.Services;

namespace Heimdall.Core.Tests;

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
        Run("Governor_SensitivityOnSyntheticThermalRamps", Governor_SensitivityOnSyntheticThermalRamps);
        Run("SessionAnalyzer_ReplaysLegacyDec10GpuCsvFormats", SessionAnalyzer_ReplaysLegacyDec10GpuCsvFormats);
        Run("GovernorFloors_EnforcesCpuAndGpuMinimumClamps", GovernorFloors_EnforcesCpuAndGpuMinimumClamps);
        Run("SimulatedSensorOverride_OverridesGovernorInputsWithoutTouchingRealSensors", SimulatedSensorOverride_OverridesGovernorInputsWithoutTouchingRealSensors);
        Run("SimulatedSensorOverride_DithersNonFreezePresetsForFullStepDownAndStillFaultsOnFreeze", SimulatedSensorOverride_DithersNonFreezePresetsForFullStepDownAndStillFaultsOnFreeze);
        Run("WatchdogProtocol_ConcurrentSaveAndLoadDoesNotThrow", WatchdogProtocol_ConcurrentSaveAndLoadDoesNotThrow);
        Run("Governor_SteadyStateDualPlateauWithLivePowerDoesNotFalseFault", Governor_SteadyStateDualPlateauWithLivePowerDoesNotFalseFault);
        Run("Governor_AutoRecoveryFromHighTempFreezeClearsStaleBuffer", Governor_AutoRecoveryFromHighTempFreezeClearsStaleBuffer);
        Run("Governor_FormatActionSummaryUsesActiveVerbsAndLoggerThrottlesFaultHeartbeats", Governor_FormatActionSummaryUsesActiveVerbsAndLoggerThrottlesFaultHeartbeats);
        Run("WatchdogProtocol_FindsStaleStatesAndRetriesJsonException", WatchdogProtocol_FindsStaleStatesAndRetriesJsonException);
        Run("AppSettingsStore_SanitizesGovernorFloorsAndPersistsGpuClampMHz", AppSettingsStore_SanitizesGovernorFloorsAndPersistsGpuClampMHz);
        Run("SimulatedSensorOverride_BoundaryTempsHoldExactFilteredValues", SimulatedSensorOverride_BoundaryTempsHoldExactFilteredValues);
        Run("WatchdogProtocol_HeartbeatLoopFreshnessGating", WatchdogProtocol_HeartbeatLoopFreshnessGating);
        Run("Governor_StuckSensorUnderRisingLoadFaults_CpuAndGpu", Governor_StuckSensorUnderRisingLoadFaults_CpuAndGpu);
        Run("Governor_SteadyLoadPlateauDoesNotFault", Governor_SteadyLoadPlateauDoesNotFault);
        Run("Governor_IdlePlateauDoesNotFault", Governor_IdlePlateauDoesNotFault);
        Run("Governor_EcoCpuSaturationWithoutHwinfoDoesNotFalseFaultWhenGpuMoves", Governor_EcoCpuSaturationWithoutHwinfoDoesNotFalseFaultWhenGpuMoves);
        Run("TestHarnessSecurity_RejectsNonAdminAndUserWritableFolderAndAcceptsAdminOnlyAcl", TestHarnessSecurity_RejectsNonAdminAndUserWritableFolderAndAcceptsAdminOnlyAcl);
        Run("WatchdogProtocol_ExtendedStateBakFallbackAndRecoveryCompletedStaleScan", WatchdogProtocol_ExtendedStateBakFallbackAndRecoveryCompletedStaleScan);
        Run("GigabyteWmiWriter_EcFlagValidationRejectsOutOfRangeValues", GigabyteWmiWriter_EcFlagValidationRejectsOutOfRangeValues);
        Run("HardwareFailsafeRestorer_SafeEcRestoreOrderAndOwnership", HardwareFailsafeRestorer_SafeEcRestoreOrderAndOwnership);
        Run("TelemetrySanity_FiltersStallTachUnderflowRpmAtZeroDuty", TelemetrySanity_FiltersStallTachUnderflowRpmAtZeroDuty);
        Run("AcBatteryDrainTracker_IgnoresChargeStop80SignFlipAndDetectsRealDrain", AcBatteryDrainTracker_IgnoresChargeStop80SignFlipAndDetectsRealDrain);
        Run("Governor_NoHwinfoCpuFanDutyCrossCheck_FaultsWhenDecoupledAndIgnoresModeChangeOrGpuLoad", Governor_NoHwinfoCpuFanDutyCrossCheck_FaultsWhenDecoupledAndIgnoresModeChangeOrGpuLoad);
        Run("Governor_DoesNotFalseFaultOnSteadyClampedPlateauWithDtsWobbleOrStaleGpuTransition", Governor_DoesNotFalseFaultOnSteadyClampedPlateauWithDtsWobbleOrStaleGpuTransition);
        Run("Governor_DoesNotEscalateWarningToClampBelowWarnThreshold", Governor_DoesNotEscalateWarningToClampBelowWarnThreshold);
        Run("GigabyteWmiWriter_PolarityAndGetterSourceOfTruthRestoreFallback", GigabyteWmiWriter_PolarityAndGetterSourceOfTruthRestoreFallback);
        Run("ThermalGuard_UsesMaxOfEcAndNvmlGpuAndMaxOfCpuSourcesAndHotspot", ThermalGuard_UsesMaxOfEcAndNvmlGpuAndMaxOfCpuSourcesAndHotspot);
        Run("GpuSweepAnalyzer_FiltersActiveRowsAndComputesHeatDrift", GpuSweepAnalyzer_FiltersActiveRowsAndComputesHeatDrift);
        Run("AppSettingsV2_DefaultsHaveEfficiencyProvisionalLabelsAndNoUniversalFpsPct", AppSettingsV2_DefaultsHaveEfficiencyProvisionalLabelsAndNoUniversalFpsPct);
        Run("AppSettingsV2_MigratesV1FileWithoutDataLossAndMapsLegacyEco", AppSettingsV2_MigratesV1FileWithoutDataLossAndMapsLegacyEco);
        Run("AppSettingsV2_SaveLoadRoundtripSanitizesFloorsTierOrderingAndNoArmedPersist", AppSettingsV2_SaveLoadRoundtripSanitizesFloorsTierOrderingAndNoArmedPersist);
        Run("AppSettingsV2_CorruptPrimaryFallsBackToBakAndPreservesCorruptCopy", AppSettingsV2_CorruptPrimaryFallsBackToBakAndPreservesCorruptCopy);
        Run("AppSettingsStore_LegacySaveMergesWithoutWipingV2Fields", AppSettingsStore_LegacySaveMergesWithoutWipingV2Fields);
        Run("ThermalGuard_ReplayThermalGuard_VerifiesMultiSourceAndPhaseDCsv", ThermalGuard_ReplayThermalGuard_VerifiesMultiSourceAndPhaseDCsv);
        Run("ProfileSafetyFloor_StaticMatrixBlocksQuietOnPerfBalancedAndEnforcesDataDerivedFloors", ProfileSafetyFloor_StaticMatrixBlocksQuietOnPerfBalancedAndEnforcesDataDerivedFloors);
        Run("ProfileSafetyFloor_DynamicThermalFloorFiltersSpikesEngagesAt5sAndReleasesWith30sHysteresis", ProfileSafetyFloor_DynamicThermalFloorFiltersSpikesEngagesAt5sAndReleasesWith30sHysteresis);
        Run("ProfileClampCalculator_MinProfileClampAcrossProfilesAndAcBatteryMidClamp", ProfileClampCalculator_MinProfileClampAcrossProfilesAndAcBatteryMidClamp);
        Run("Governor_TwoTierGraduatedClamp_EscalatesStepsDownAndHandlesSevereOvershoot", Governor_TwoTierGraduatedClamp_EscalatesStepsDownAndHandlesSevereOvershoot);
        Run("Governor_TwoTierReplay_ZeroFalseClampsAcrossAllRealAndDec10Csvs", Governor_TwoTierReplay_ZeroFalseClampsAcrossAllRealAndDec10Csvs);
        Run("SessionAnalyzer_ScanLiveCsvForGuardCutoffs_FindsUnmarkedGapCutoffsAndFlagsSweep", SessionAnalyzer_ScanLiveCsvForGuardCutoffs_FindsUnmarkedGapCutoffsAndFlagsSweep);
        Run("GpuClockController_LockPreservesPriorMarkerOnRelockFailureAndDeletesWhenNoPriorLock", GpuClockController_LockPreservesPriorMarkerOnRelockFailureAndDeletesWhenNoPriorLock);
        Run("HardwareReconciler_TurboPreservation_DoesNotClaimOrReleasePreExisting229", HardwareReconciler_TurboPreservation_DoesNotClaimOrReleasePreExisting229);
        Run("HardwareReconciler_ExternalFanDrift_DetectsAndReassertsWithCooldown", HardwareReconciler_ExternalFanDrift_DetectsAndReassertsWithCooldown);
        Run("HardwareReconciler_StatelessAcDcCaps_AndTwoTierClampWithResume", HardwareReconciler_StatelessAcDcCaps_AndTwoTierClampWithResume);
        Run("HardwareReconciler_InvertedDynamicBoostRestore_AndEcFanModes", HardwareReconciler_InvertedDynamicBoostRestore_AndEcFanModes);
        Run("HardwareReconciler_RelockGpuFailure_RetainsPriorLockOwnership", HardwareReconciler_RelockGpuFailure_RetainsPriorLockOwnership);
        Run("HardwareReconciler_FailsafeRelease_SensorFaultWatchdogDeathAndRestoreOrder", HardwareReconciler_FailsafeRelease_SensorFaultWatchdogDeathAndRestoreOrder);
        Run("WatchdogSupervisor_UnifiedActivationHeartbeatGatingAndUnexpectedDeath", WatchdogSupervisor_UnifiedActivationHeartbeatGatingAndUnexpectedDeath);
        Run("EcWriteMutex_WatchdogBoundedWaitProceedsWhenHeldByHungWriterAndHandlesAbandonment", EcWriteMutex_WatchdogBoundedWaitProceedsWhenHeldByHungWriterAndHandlesAbandonment);
        Run("FanReleaseLadder_StagedStepDownWithSlopeGuardAnd180sRetriggerHold", FanReleaseLadder_StagedStepDownWithSlopeGuardAnd180sRetriggerHold);
        Run("AppCoordinator_UnifiedWatchdogOnNonGovernorProfileWritesAndFullLifecycle", AppCoordinator_UnifiedWatchdogOnNonGovernorProfileWritesAndFullLifecycle);
        Run("AppSettingsV2_PersistsConfigurableFanReleaseLadderSettings", AppSettingsV2_PersistsConfigurableFanReleaseLadderSettings);
        Run("HardwareDesiredStateResolver_FanPrecedenceHigherDutyAlwaysWins", HardwareDesiredStateResolver_FanPrecedenceHigherDutyAlwaysWins);
        Run("HardwareReconciler_LadderDutyTransitionsRaiseZeroFalseExternalFanDrift", HardwareReconciler_LadderDutyTransitionsRaiseZeroFalseExternalFanDrift);
        Run("HardwareReconciler_DeterministicPauseHookFiresAfterWriteAheadAndBeforeWrite", HardwareReconciler_DeterministicPauseHookFiresAfterWriteAheadAndBeforeWrite);
        Run("Hardening_ManagedPlanBothSourcesAndWatchdogNormalCapsRestoreBeforeOriginalPlan", Hardening_ManagedPlanBothSourcesAndWatchdogNormalCapsRestoreBeforeOriginalPlan);
        Run("HardwareReconciler_RejectsCpuClampWhenManagedPlanNotActiveAndReclaims", HardwareReconciler_RejectsCpuClampWhenManagedPlanNotActiveAndReclaims);
        Run("AppCoordinator_MidWarningExternalTurboDropClaimsOwnershipAndApplies229", AppCoordinator_MidWarningExternalTurboDropClaimsOwnershipAndApplies229);
        Run("HardwareReconciler_UnverifiedWriteStillClaimsOwnershipAndAvoidsRetrySpam", HardwareReconciler_UnverifiedWriteStillClaimsOwnershipAndAvoidsRetrySpam);
        Run("HwinfoAndCsv_LogsGpuMemoryJunctionWithoutTriggeringThermalGuardCutoff", HwinfoAndCsv_LogsGpuMemoryJunctionWithoutTriggeringThermalGuardCutoff);
        Run("ProfileSafetyMatrixMapper_MatchesProfileSafetyFloorAndDynamicTrackerForEveryCell", ProfileSafetyMatrixMapper_MatchesProfileSafetyFloorAndDynamicTrackerForEveryCell);
        Run("ProfileReadbackVerifier_FlagsFanGpuDynBoostAndCpuCapMismatches", ProfileReadbackVerifier_FlagsFanGpuDynBoostAndCpuCapMismatches);
        Run("AppCoordinator_ReleaseAllOverridesRestoresBaselineAndResetsSessionProfile", AppCoordinator_ReleaseAllOverridesRestoresBaselineAndResetsSessionProfile);
        Run("GovernorThresholdValidator_ValidatesSetAtomicallyAndRejectsInvalidOrdering", GovernorThresholdValidator_ValidatesSetAtomicallyAndRejectsInvalidOrdering);
        Run("TestSessionGuardController_OverridesNonPersistedAndRestoresBaselineOnExit", TestSessionGuardController_OverridesNonPersistedAndRestoresBaselineOnExit);
        Run("LogHygieneService_ScansAndPlansAgeAndSizeCleanupExcludingActiveAndProtectedFiles", LogHygieneService_ScansAndPlansAgeAndSizeCleanupExcludingActiveAndProtectedFiles);
        Run("CrashRecoveryInspector_InspectForensicsReportsStaleWatchdogsLastRowsAndNonAdminLimitations", CrashRecoveryInspector_InspectForensicsReportsStaleWatchdogsLastRowsAndNonAdminLimitations);
        Run("SessionAnalyzer_BackgroundLargeCsvFullCutoffScanDoesNotBlockCaller", SessionAnalyzer_BackgroundLargeCsvFullCutoffScanDoesNotBlockCaller);
        Run("SessionAnalyzer_Streaming30000RowCsvMatchesExactCountsWithBoundedMemory", SessionAnalyzer_Streaming30000RowCsvMatchesExactCountsWithBoundedMemory);
        Run("AppCoordinator_ManagedPlanLifecycleRoutesExclusivelyThroughReconcilerAdapter", AppCoordinator_ManagedPlanLifecycleRoutesExclusivelyThroughReconcilerAdapter);
        Run("AppCoordinator_BatteryChargeLimitRoutesThroughReconcilerWithReadbackAndNoWatchdog", AppCoordinator_BatteryChargeLimitRoutesThroughReconcilerWithReadbackAndNoWatchdog);
        Run("PowerBattery_ChargeReadbackMismatchDetectedWhenActualDiffersFromRequested", PowerBattery_ChargeReadbackMismatchDetectedWhenActualDiffersFromRequested);
        Run("HardwareReconciler_ClampHardSyncsNormalCapsNotClampedCapsToWatchdog", HardwareReconciler_ClampHardSyncsNormalCapsNotClampedCapsToWatchdog);
        Run("WatchdogProtocol_ResolveHeartbeatFileNameReplacesJsonWithTxt", WatchdogProtocol_ResolveHeartbeatFileNameReplacesJsonWithTxt);
        Run("CrashRecoveryInspector_InspectForensicsSeedsOldKp41OnFirstRun", CrashRecoveryInspector_InspectForensicsSeedsOldKp41OnFirstRun);
        Run("ThermalGuardTierResolver_EnforcesTestSessionOverArmedOverUnarmedAndFaultFallback", ThermalGuardTierResolver_EnforcesTestSessionOverArmedOverUnarmedAndFaultFallback);
        Run("ThermalGuard_TierChangeResetsDebouncePreservesLatchAndKeepsQuitWordingCutoffOnly", ThermalGuard_TierChangeResetsDebouncePreservesLatchAndKeepsQuitWordingCutoffOnly);
        Run("CsvTelemetryLogger_AppendsGovArmedAndGuardTierTrailingColumns", CsvTelemetryLogger_AppendsGovArmedAndGuardTierTrailingColumns);
        Run("HotkeyValidator_AndErrorDecoder_RejectUnsafeChordsAndDecode1409", HotkeyValidator_AndErrorDecoder_RejectUnsafeChordsAndDecode1409);
        Run("HotkeyRegistrationManager_PingPongRollbackPreservesPreviousOn1409AndPersistsIsolated", HotkeyRegistrationManager_PingPongRollbackPreservesPreviousOn1409AndPersistsIsolated);
        Run("TemperatureGovernor_NoHwinfoFanDutyCrossCheck_IgnoresZeroRpmSpinUpAndModeChanges", TemperatureGovernor_NoHwinfoFanDutyCrossCheck_IgnoresZeroRpmSpinUpAndModeChanges);
        Run("AppSettingsV2_SanitizePreservesProvisionalFlagsAndPopulatesStage7aDefaultsOnLegacyJson", AppSettingsV2_SanitizePreservesProvisionalFlagsAndPopulatesStage7aDefaultsOnLegacyJson);
        Run("InstallSecurityValidator_RejectsUserWritablePathsAndAcceptsAdminOnlyAcl", InstallSecurityValidator_RejectsUserWritablePathsAndAcceptsAdminOnlyAcl);
        Run("AppPaths_ResolvesProgramDataStateAndSiblingOnlyWatchdogInRelease", AppPaths_ResolvesProgramDataStateAndSiblingOnlyWatchdogInRelease);
        Run("AutostartTaskService_BuildsCompliantTaskXmlAndRefusesInsecureInstallPath", AutostartTaskService_BuildsCompliantTaskXmlAndRefusesInsecureInstallPath);
        Run("AutostartTaskService_RegistersAndRemovesViaMockSchtasksWhenSecure", AutostartTaskService_RegistersAndRemovesViaMockSchtasksWhenSecure);
        Run("BootPlanRecoveryService_ScrubsStrandedClampCapsWithoutActivatingAndRestoresActiveManagedPlan", BootPlanRecoveryService_ScrubsStrandedClampCapsWithoutActivatingAndRestoresActiveManagedPlan);
        Run("DeferredAutoArmController_Waits3ValidTicksTimesOutAt60sAndRespectsBootLoopBreaker", DeferredAutoArmController_Waits3ValidTicksTimesOutAt60sAndRespectsBootLoopBreaker);
        Run("AppSettingsV2_Stage7SettingsRoundtripAndIsolatedSavePreservesProfile", AppSettingsV2_Stage7SettingsRoundtripAndIsolatedSavePreservesProfile);
        Run("BootPlanRecoveryService_SkipsNonAdminAndNoOpsWhenCapsNormal", BootPlanRecoveryService_SkipsNonAdminAndNoOpsWhenCapsNormal);
        Run("GpuClockController_GetDefaultMarkerPath_RoutesProgramFilesToProgramDataState", GpuClockController_GetDefaultMarkerPath_RoutesProgramFilesToProgramDataState);
        Run("HardwareCompatibilityGate_AllowsVerifiedAorus16xAsgAndFlagsBiosMismatch", HardwareCompatibilityGate_AllowsVerifiedAorus16xAsgAndFlagsBiosMismatch);
        Run("HardwareCompatibilityGate_BlocksUnverifiedModelWrongSkuAndMissingDmi", HardwareCompatibilityGate_BlocksUnverifiedModelWrongSkuAndMissingDmi);
        Run("AppCoordinator_RefusesAllEcGpuPowerAndArmWritesWhenHardwareUnverified", AppCoordinator_RefusesAllEcGpuPowerAndArmWritesWhenHardwareUnverified);
        Run("HardwareCompatibilityGate_CliWriteGuardHelperBlocksUnverifiedAndAllowsVerified", HardwareCompatibilityGate_CliWriteGuardHelperBlocksUnverifiedAndAllowsVerified);
        Run("HardwareCompatibilityGate_LocksWritesOnBiosMismatchUntilAcceptedPerVersion", HardwareCompatibilityGate_LocksWritesOnBiosMismatchUntilAcceptedPerVersion);
        Run("AppCoordinator_LocksOnUnacceptedBiosMismatchAndUnlocksAfterExplicitAcceptance", AppCoordinator_LocksOnUnacceptedBiosMismatchAndUnlocksAfterExplicitAcceptance);
        Run("AppSettingsV2_SetupPresetsDefaultsSanitizeAndIsolatedSave", AppSettingsV2_SetupPresetsDefaultsSanitizeAndIsolatedSave);
        Run("SetupPresetCatalog_FindMatchingSetupId_DetectsExactMatchAndClearsOnDrift", SetupPresetCatalog_FindMatchingSetupId_DetectsExactMatchAndClearsOnDrift);
        Run("AppCoordinator_ApplySetupBundle_AppliesAtomicallyAndRespectsSafetyFloor", AppCoordinator_ApplySetupBundle_AppliesAtomicallyAndRespectsSafetyFloor);
        Run("AppCoordinator_ApplySetupBundle_BlockedWhenHardwareUnverified", AppCoordinator_ApplySetupBundle_BlockedWhenHardwareUnverified);
        Run("HwinfoSharedMemoryReader_RejectsDeadSignatureAndStalePollTime", HwinfoSharedMemoryReader_RejectsDeadSignatureAndStalePollTime);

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
            if (File.Exists(tempFile + ".bak")) File.Delete(tempFile + ".bak");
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
            // Both CPU and GPU frozen while independent load ramps +30W (>= 15W) -> SensorFault at 30s
            last = EvalAt(gov, t0, s, 72, 60, 40.0 + Math.Min(30.0, s));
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
            AssertTrue(text.Contains("WOULD_CLAMP_MODERATE", StringComparison.Ordinal), "Expected WOULD_CLAMP_MODERATE entry");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            if (File.Exists(tempFile + ".bak")) File.Delete(tempFile + ".bak");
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
                BaselineNvThermalTarget = 0,
                FixedFanOverrideOwned = true,
                GpuClocksLocked = true,
                PausedAutoPowerPlanPath = @"C:\Users\testuser\AppData\Local\AutoPowerPlan\AutoPowerPlan.exe"
            };
            WatchdogProtocol.SaveState(statePath, st);
            WatchdogState? loaded = WatchdogProtocol.LoadState(statePath);
            AssertTrue(loaded != null, "Expected non-null WatchdogState");
            AssertEqual(12345, loaded!.ParentPid);
            AssertEqual(false, loaded.CleanExit);
            AssertEqual(true, loaded.FixedFanOverrideOwned);
            AssertEqual(true, loaded.GpuClocksLocked);
            AssertEqual(@"C:\Users\testuser\AppData\Local\AutoPowerPlan\AutoPowerPlan.exe", loaded.PausedAutoPowerPlanPath);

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
            Power Scheme GUID: 42adf2ea-aca5-4f1e-b47c-9c75b185ea18  (Heimdall)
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
        string tempFile = Path.Combine(Path.GetTempPath(), $"board-settings-test-{Guid.NewGuid():N}.json");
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
            if (File.Exists(tempFile + ".bak")) File.Delete(tempFile + ".bak");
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
            if (File.Exists(tempFile + ".bak")) File.Delete(tempFile + ".bak");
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
        AssertEqual("DisplayClock", NvmlReader.FormatThrottleMask(0x100));
        AssertEqual("Unknown(0x200)", NvmlReader.FormatThrottleMask(0x200));
        AssertEqual("Unknown(0x400)", NvmlReader.FormatThrottleMask(0x400));
        AssertEqual("SwPowerCap|Unknown(0x400)", NvmlReader.FormatThrottleMask(0x404));
        AssertEqual("SwThermal|DisplayClock|Unknown(0xA00)", NvmlReader.FormatThrottleMask(0xB20));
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

        // Case B: GPU stuck at 74C for 30s while GPU power rises +20W (>= 15W) -> faults
        var govPlat = new TemperatureGovernor();
        GovernorEvaluation platEval = govPlat.Evaluate(
            t0,
            new EcTelemetry { IsAvailable = true, CpuTempC = 75, GpuTempC = 74, Fan1Rpm = 3300, Fan2Rpm = 3100 },
            new GpuTelemetry { IsAvailable = true, TempC = 74, PowerWatts = 70.0 },
            onAcPower: true);
        for (int s = 1; s <= 31; s++)
        {
            platEval = govPlat.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 75 + (s % 2), GpuTempC = 74, Fan1Rpm = 3300 + (s % 10), Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 74, PowerWatts = 70.0 + Math.Min(20.0, s * 0.8) },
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

    private static void Governor_SensitivityOnSyntheticThermalRamps()
    {
        var cfg = new GovernorConfig();
        var t0 = new DateTime(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);

        static (int WarnSec, int WarnTemp, string WarnReason, int ClampSec, int ClampTemp, string ClampReason) RunGpuRamp(
            GovernorConfig c, DateTime startUtc, double rateCPerSec, double startC = 65.0, int maxSec = 180)
        {
            var gov = new TemperatureGovernor(c);
            int wSec = -1, wTemp = -1, cSec = -1, cTemp = -1;
            string wReason = "", cReason = "";

            for (int s = 0; s <= maxSec; s++)
            {
                int gpu = (int)Math.Round(startC + rateCPerSec * s);
                int cpu = 70 + (s % 2);
                GovernorEvaluation ev = gov.Evaluate(
                    startUtc.AddSeconds(s),
                    new EcTelemetry { IsAvailable = true, CpuTempC = cpu, GpuTempC = gpu, Fan1Rpm = 3400 + s, Fan2Rpm = 3250 + s },
                    new GpuTelemetry { IsAvailable = true, TempC = gpu, PowerWatts = 90.0 },
                    onAcPower: true);

                if (wSec < 0 && ev.State == GovernorState.Warning)
                {
                    wSec = s;
                    wTemp = gpu;
                    wReason = ev.Reason;
                }
                if (cSec < 0 && ev.State == GovernorState.Clamp)
                {
                    cSec = s;
                    cTemp = gpu;
                    cReason = ev.Reason;
                    break;
                }
            }
            return (wSec, wTemp, wReason, cSec, cTemp, cReason);
        }

        static (int WarnSec, int WarnTemp, string WarnReason, int ClampSec, int ClampTemp, string ClampReason) RunCpuRamp(
            GovernorConfig c, DateTime startUtc, double rateCPerSec, double startC = 72.0, int maxSec = 80)
        {
            var gov = new TemperatureGovernor(c);
            int wSec = -1, wTemp = -1, cSec = -1, cTemp = -1;
            string wReason = "", cReason = "";

            for (int s = 0; s <= maxSec; s++)
            {
                int cpu = (int)Math.Round(startC + rateCPerSec * s);
                int gpu = 65 + (s % 2);
                GovernorEvaluation ev = gov.Evaluate(
                    startUtc.AddSeconds(s),
                    new EcTelemetry { IsAvailable = true, CpuTempC = cpu, GpuTempC = gpu, Fan1Rpm = 3500 + s, Fan2Rpm = 3350 + s },
                    new GpuTelemetry { IsAvailable = true, TempC = gpu, PowerWatts = 70.0 },
                    onAcPower: true);

                if (wSec < 0 && ev.State == GovernorState.Warning)
                {
                    wSec = s;
                    wTemp = cpu;
                    wReason = ev.Reason;
                }
                if (cSec < 0 && ev.State == GovernorState.Clamp)
                {
                    cSec = s;
                    cTemp = cpu;
                    cReason = ev.Reason;
                    break;
                }
            }
            return (wSec, wTemp, wReason, cSec, cTemp, cReason);
        }

        foreach (double rate in new[] { 0.15, 0.25, 0.50, 1.00 })
        {
            var r = RunGpuRamp(cfg, t0, rate);
            AssertTrue(r.WarnSec >= 0, $"GPU ramp +{rate:F2}C/s failed to Warn");
            AssertTrue(r.ClampSec >= 0, $"GPU ramp +{rate:F2}C/s failed to Clamp");
            AssertTrue(r.WarnTemp <= cfg.GpuWarnC + 2, $"GPU ramp +{rate:F2}C/s Warn too late at {r.WarnTemp}C");
            AssertTrue(r.ClampTemp <= cfg.GpuClampC + 2, $"GPU ramp +{rate:F2}C/s Clamp too late at {r.ClampTemp}C");
            Console.WriteLine($"  [SENS-GPU +{rate:F2}C/s] Warn t={r.WarnSec}s @{r.WarnTemp}C ({r.WarnReason}) | Clamp t={r.ClampSec}s @{r.ClampTemp}C (lead={r.ClampSec - r.WarnSec}s; {r.ClampReason})");
        }

        foreach (double rate in new[] { 0.50, 1.00 })
        {
            var r = RunCpuRamp(cfg, t0, rate);
            AssertTrue(r.WarnSec >= 0, $"CPU ramp +{rate:F2}C/s failed to Warn");
            AssertTrue(r.ClampSec >= 0, $"CPU ramp +{rate:F2}C/s failed to Clamp");
            AssertTrue(r.WarnTemp <= cfg.CpuWarnC + 2, $"CPU ramp +{rate:F2}C/s Warn too late at {r.WarnTemp}C");
            AssertTrue(r.ClampTemp <= cfg.CpuClampC + 2, $"CPU ramp +{rate:F2}C/s Clamp too late at {r.ClampTemp}C");
            Console.WriteLine($"  [SENS-CPU +{rate:F2}C/s] Warn t={r.WarnSec}s @{r.WarnTemp}C ({r.WarnReason}) | Clamp t={r.ClampSec}s @{r.ClampTemp}C (lead={r.ClampSec - r.WarnSec}s; {r.ClampReason})");
        }
    }

    private static void SessionAnalyzer_ReplaysLegacyDec10GpuCsvFormats()
    {
        string smiCsv = Path.Combine(Path.GetTempPath(), $"aorus-leg-smi-{Guid.NewGuid():N}.csv");
        string gccCsv = Path.Combine(Path.GetTempPath(), $"aorus-leg-gcc-{Guid.NewGuid():N}.csv");
        try
        {
            // Write UTF-16LE + FF FE BOM like nvidia-smi redirected in PowerShell (eco-mine.csv)
            byte[] bomText = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("""
                timestamp, temperature.gpu, clocks.current.sm [MHz], power.draw [W]
                2026/12/10 13:00:00.000, 76, 2070 MHz, 84.0 W
                2026/12/10 13:00:05.000, 79, 2070 MHz, 85.0 W
                2026/12/10 13:00:10.000, 82, 2070 MHz, 85.0 W
                """)];
            File.WriteAllBytes(smiCsv, bomText);
            LegacyReplayReport r1 = SessionAnalyzer.ReplayLegacyGpuCsv(smiCsv, new GovernorConfig(), interpolateTo1Hz: true);
            AssertEqual(3, r1.RawSampleCount);
            AssertEqual(82, r1.GpuMaxC);
            AssertTrue(r1.Transitions.Any(t => t.Action == "WouldRampFans"), "Expected Warning on 82C nvidia-smi legacy ramp");

            // Write mixed ASCII header + UTF-16LE body like PowerShell >> gcc-eco.csv
            byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes("time, temp, power, clock, limit, rpm1, rpm2\r\n");
            byte[] bodyBytes = System.Text.Encoding.Unicode.GetBytes("13:06:22, 81, 77.35, 1995, 78.11, 3438, 3297\r\n13:06:27, 84, 80.99, 1980, 79.10, 3450, 3291\r\n");
            File.WriteAllBytes(gccCsv, [.. headerBytes, .. bodyBytes]);

            LegacyReplayReport r2 = SessionAnalyzer.ReplayLegacyGpuCsv(gccCsv, new GovernorConfig(), interpolateTo1Hz: true);
            AssertEqual(2, r2.RawSampleCount);
            AssertEqual(84, r2.GpuMaxC);
            AssertTrue(r2.Transitions.Any(t => t.Action == "WouldRampFans"), "Expected Warning on mixed UTF-16LE GCC legacy CSV");
        }
        finally
        {
            if (File.Exists(smiCsv)) File.Delete(smiCsv);
            if (File.Exists(gccCsv)) File.Delete(gccCsv);
        }
    }

    private static void GovernorFloors_EnforcesCpuAndGpuMinimumClamps()
    {
        CpuFreqCapProfile zeroClamp = WindowsPowerController.SanitizeGovernorClampCaps(new CpuFreqCapProfile(0, 0));
        AssertEqual(2000, zeroClamp.ProcFreqMaxMHz);
        AssertEqual(2400, zeroClamp.ProcFreqMax1MHz);

        CpuFreqCapProfile lowClamp = WindowsPowerController.SanitizeGovernorClampCaps(new CpuFreqCapProfile(400, 500));
        AssertEqual(WindowsPowerController.MinGovernorClampEcoreMHz, lowClamp.ProcFreqMaxMHz);
        AssertEqual(WindowsPowerController.MinGovernorClampPcoreMHz, lowClamp.ProcFreqMax1MHz);

        AssertEqual(GpuClockController.MinGovernorClampMaxMHz, GpuClockController.SanitizeGovernorClampMaxMHz(210));
        AssertEqual(GpuClockController.MaxGovernorClampMaxMHz, GpuClockController.SanitizeGovernorClampMaxMHz(3105));
        AssertEqual(1500, GpuClockController.SanitizeGovernorClampMaxMHz(1500));
    }

    private static void SimulatedSensorOverride_OverridesGovernorInputsWithoutTouchingRealSensors()
    {
        var realEc = new EcTelemetry { IsAvailable = true, CpuTempC = 52, GpuTempC = 48, FixedFanStatus = 0, FixedFanSpeed = 0, Fan1Rpm = 2200, Fan2Rpm = 2100 };
        var realGpu = new GpuTelemetry { IsAvailable = true, TempC = 47, PowerWatts = 14.0 };
        var realHw = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 51.0, CoreMaxTempC = 52.0, CpuPackagePowerW = 18.0 };

        var sim = new SimulatedSensorOverride { Enabled = true, CpuTempC = 96, GpuTempC = 86 };
        var (govEc, govGpu, govHw) = sim.ApplyForGovernor(realEc, realGpu, realHw);

        AssertEqual(96, govEc.CpuTempC);
        AssertEqual(86, govEc.GpuTempC);
        AssertEqual(86, govGpu.TempC);
        AssertEqual(96.0, govHw!.CpuPackageTempC);

        // Real ThermalGuard sees original idle temps -> GuardState.Ok
        var guard = new ThermalGuard { CpuCutoffC = 88, CpuWarnC = 84, GpuCutoffC = 82, GpuWarnC = 79 };
        var (gState, _) = guard.Evaluate(realEc, realGpu);
        AssertEqual(GuardState.Ok, gState);
    }

    private static void SimulatedSensorOverride_DithersNonFreezePresetsForFullStepDownAndStillFaultsOnFreeze()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc);
        var realEc = new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 45, Fan1Rpm = 2400, Fan2Rpm = 2300 };
        var realGpu = new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 14.0 };
        var realHw = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 50.0, CoreMaxTempC = 50.0, CpuPackagePowerW = 20.0 };

        // 1. Sustained Clamp (96/86) for 40s must stay Clamp (no false 30s stuck-sensor SensorFault),
        //    while 3-sample median filtering keeps filtered temp exact and slope flat.
        var simClamp = new SimulatedSensorOverride { Enabled = true, CpuTempC = 96, GpuTempC = 86 };
        GovernorEvaluation lastEval = null!;
        for (int s = 0; s < 40; s++)
        {
            var (govEc, govGpu, govHw) = simClamp.ApplyForGovernor(realEc, realGpu, realHw, tickIndex: s);
            lastEval = gov.Evaluate(t0.AddSeconds(s), govEc, govGpu, onAcPower: true, hwinfo: govHw);
            AssertEqual(GovernorState.Clamp, lastEval.State, $"Clamp hold at s={s}");
        }
        AssertEqual(96.0, lastEval.Cpu.FilteredTempC);
        AssertEqual(86.0, lastEval.Gpu.FilteredTempC);
        AssertTrue(lastEval.Cpu.SlopeCPerSec.HasValue && Math.Abs(lastEval.Cpu.SlopeCPerSec.Value) < 0.01,
            $"Expected flat filtered CPU slope, got {lastEval.Cpu.SlopeCPerSec}");

        // 2. Holding 96/86 for 40s escalates Moderate -> Hard at s=10; Cool (68/60) for 32 ticks steps down Hard -> Moderate
        AssertEqual(GovernorClampTier.Hard, lastEval.ClampTier, "Expected 40s hold at 96/86 to escalate Moderate -> Hard");
        var simCool = new SimulatedSensorOverride { Enabled = true, CpuTempC = 68, GpuTempC = 60 };
        for (int s = 40; s < 72; s++)
        {
            var (govEc, govGpu, govHw) = simCool.ApplyForGovernor(realEc, realGpu, realHw, tickIndex: s - 40);
            lastEval = gov.Evaluate(t0.AddSeconds(s), govEc, govGpu, onAcPower: true, hwinfo: govHw);
            AssertTrue(lastEval.State != GovernorState.SensorFault, $"Unexpected SensorFault during step-down 1 at s={s}: {lastEval.Reason}");
            if (s < 71)
                AssertEqual(GovernorClampTier.Hard, lastEval.ClampTier, $"Should remain Clamp(Hard) before 30s cooldown at s={s}");
        }
        AssertEqual(GovernorState.Clamp, lastEval.State, "Expected Clamp(Hard) -> Clamp(Moderate) after first 30s Cool hold");
        AssertEqual(GovernorClampTier.Moderate, lastEval.ClampTier, "Expected Moderate tier after first 30s Cool hold");

        // 3. Continue Cool (68/60) for 32 more ticks -> transitions cleanly Clamp(Moderate) -> Warning
        for (int s = 72; s < 104; s++)
        {
            var (govEc, govGpu, govHw) = simCool.ApplyForGovernor(realEc, realGpu, realHw, tickIndex: s - 40);
            lastEval = gov.Evaluate(t0.AddSeconds(s), govEc, govGpu, onAcPower: true, hwinfo: govHw);
            AssertTrue(lastEval.State != GovernorState.SensorFault, $"Unexpected SensorFault during step-down 2 at s={s}: {lastEval.Reason}");
        }
        AssertEqual(GovernorState.Warning, lastEval.State, "Expected Clamp(Moderate) -> Warning after second 30s Cool hold");

        // 4. Continue Cool (68/60) for 32 more ticks -> transitions cleanly Warning -> Normal
        for (int s = 104; s < 136; s++)
        {
            var (govEc, govGpu, govHw) = simCool.ApplyForGovernor(realEc, realGpu, realHw, tickIndex: s - 40);
            lastEval = gov.Evaluate(t0.AddSeconds(s), govEc, govGpu, onAcPower: true, hwinfo: govHw);
            AssertTrue(lastEval.State != GovernorState.SensorFault, $"Unexpected SensorFault during step-down 3 at s={s}: {lastEval.Reason}");
        }
        AssertEqual(GovernorState.Normal, lastEval.State, "Expected Warning -> Normal after third 30s Cool hold");

        // 4. SimulateFreeze = true MUST still bypass dither and trip SensorFault at exact 30s (both with and without live HWiNFO)
        foreach (HwinfoTelemetry? liveHw in new[] { realHw, null })
        {
            var govFreeze = new TemperatureGovernor();
            var simFreeze = new SimulatedSensorOverride { Enabled = true, CpuTempC = 76, GpuTempC = 76, SimulateFreeze = true };
            GovernorEvaluation freezeEval = null!;
            for (int s = 0; s <= 30; s++)
            {
                var (govEc, govGpu, govHw) = simFreeze.ApplyForGovernor(realEc, realGpu, liveHw, tickIndex: s);
                freezeEval = govFreeze.Evaluate(t0.AddSeconds(s), govEc, govGpu, onAcPower: true, hwinfo: govHw);
                if (s < 30)
                    AssertTrue(freezeEval.State != GovernorState.SensorFault, $"Freeze must not trip before 30s (s={s}, liveHw={liveHw != null})");
            }
            AssertEqual(GovernorState.SensorFault, freezeEval.State, $"Expected SensorFault at exact 30s when SimulateFreeze=true (liveHw={liveHw != null})");
        }
    }

    private static void WatchdogProtocol_ConcurrentSaveAndLoadDoesNotThrow()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-wd-conc-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string statePath = Path.Combine(dir, "state.json");
        try
        {
            var baseState = new WatchdogState { ParentPid = 9999, CreatedUtc = DateTime.UtcNow };
            WatchdogProtocol.SaveState(statePath, baseState);

            Exception? writerErr = null;
            Exception? readerErr = null;
            using var start = new ManualResetEventSlim(false);

            var tWriter = Task.Run(() =>
            {
                start.Wait();
                try
                {
                    for (int i = 0; i < 100; i++)
                    {
                        WatchdogProtocol.SaveState(statePath, baseState with
                        {
                            FixedFanOverrideOwned = (i % 2) == 0,
                            GpuClocksLocked = (i % 3) == 0
                        });
                    }
                }
                catch (Exception ex) { writerErr = ex; }
            });

            var tReader = Task.Run(() =>
            {
                start.Wait();
                try
                {
                    for (int i = 0; i < 200; i++)
                        _ = WatchdogProtocol.LoadState(statePath);
                }
                catch (Exception ex) { readerErr = ex; }
            });

            start.Set();
            Task.WaitAll(tWriter, tReader);
            AssertTrue(writerErr == null, $"Concurrent SaveState failed: {writerErr}");
            AssertTrue(readerErr == null, $"Concurrent LoadState failed: {readerErr}");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void Governor_SteadyStateDualPlateauWithLivePowerDoesNotFalseFault()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
        for (int s = 0; s <= 35; s++)
        {
            GovernorEvaluation ev = gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = 72, Fan1Rpm = 6400 + (s % 4) * 15, Fan2Rpm = 6100 + (s % 3) * 12 },
                new GpuTelemetry { IsAvailable = true, TempC = 72, PowerWatts = 80.0 + (s % 5) * 1.5 },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 76.0, CpuPackagePowerW = 45.0 + (s % 3), GpuHotspotTempC = 84.0 + (s % 4) * 0.4 });
            AssertEqual(GovernorState.Normal, ev.State, $"Steady gaming load at s={s} should not false-fault: {ev.Reason}");
        }
    }

    private static void Governor_AutoRecoveryFromHighTempFreezeClearsStaleBuffer()
    {
        var gov = new TemperatureGovernor();
        var t0 = new DateTime(2026, 12, 16, 0, 10, 0, DateTimeKind.Utc);
        // Frozen at 96/86C while power rises +25W -> enters Clamp then SensorFault at 30s
        for (int s = 0; s <= 30; s++)
        {
            gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 96, GpuTempC = 86, Fan1Rpm = 4000, Fan2Rpm = 3900 },
                new GpuTelemetry { IsAvailable = true, TempC = 86, PowerWatts = 50.0 + Math.Min(25.0, s) },
                onAcPower: true);
        }
        AssertEqual(GovernorState.SensorFault, gov.State);

        // Live sensors return at cool 58/46C -> MUST recover cleanly to Normal without stale 96C re-tripping Clamp
        GovernorEvaluation rec = gov.Evaluate(
            t0.AddSeconds(31),
            new EcTelemetry { IsAvailable = true, CpuTempC = 58, GpuTempC = 46, Fan1Rpm = 2400, Fan2Rpm = 2300 },
            new GpuTelemetry { IsAvailable = true, TempC = 46, PowerWatts = 12.0 },
            onAcPower: true);
        AssertEqual(GovernorState.Normal, rec.State);
        AssertEqual(58.0, rec.Cpu.FilteredTempC);
    }

    private static void Governor_FormatActionSummaryUsesActiveVerbsAndLoggerThrottlesFaultHeartbeats()
    {
        var gov = new TemperatureGovernor(new GovernorConfig { LogOnly = false });
        var t0 = new DateTime(2026, 12, 16, 0, 20, 0, DateTimeKind.Utc);
        GovernorEvaluation warn = gov.Evaluate(
            t0,
            new EcTelemetry { IsAvailable = true, CpuTempC = 89, GpuTempC = 70, Fan1Rpm = 3000, Fan2Rpm = 2900 },
            new GpuTelemetry { IsAvailable = true, TempC = 70, PowerWatts = 40.0 },
            onAcPower: true);
        AssertEqual("RAMP_FANS + notify", warn.ActionSummary);

        string tempFile = Path.Combine(Path.GetTempPath(), $"aorus-fault-hb-{Guid.NewGuid():N}.log");
        try
        {
            using (var logger = new GovernorDecisionLogger())
            {
                logger.Start(tempFile, gov.Config);
                for (int s = 1; s <= 40; s++)
                {
                    var ecMiss = new EcTelemetry { IsAvailable = true, CpuTempC = null, GpuTempC = 65 };
                    var gpu = new GpuTelemetry { IsAvailable = true, TempC = 65, PowerWatts = 20.0 };
                    logger.WriteIfRelevant(gov.Evaluate(t0.AddSeconds(s), ecMiss, gpu, onAcPower: true), ecMiss, gpu);
                }
            }
            string[] lines = File.ReadAllLines(tempFile).Where(l => l.StartsWith('[')).ToArray();
            // Transition into SensorFault (~s=6) + at most two 30s heartbeats (NOT 35 1-second lines)
            AssertTrue(lines.Length <= 3, $"Expected SensorFault heartbeats throttled to 30s, got {lines.Length} lines");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            if (File.Exists(tempFile + ".bak")) File.Delete(tempFile + ".bak");
        }
    }

    private static void WatchdogProtocol_FindsStaleStatesAndRetriesJsonException()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-wd-stale-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string stPath = Path.Combine(dir, "watchdog-state-app-999999-test.json");
        string hbPath = Path.Combine(dir, "watchdog-hb-app-999999-test.txt");
        try
        {
            WatchdogProtocol.SaveState(stPath, new WatchdogState
            {
                ParentPid = 999999,
                ParentStartTimeUtc = DateTime.UtcNow.AddMinutes(-5),
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5),
                CleanExit = false,
                WatchdogTriggered = false,
                FixedFanOverrideOwned = true,
                GpuClocksLocked = true
            });
            File.WriteAllText(hbPath, "123");

            var stale = WatchdogProtocol.FindStaleUnrecoveredStates(dir, Environment.ProcessId);
            AssertEqual(1, stale.Count);
            AssertEqual(true, stale[0].State.GpuClocksLocked);

            WatchdogProtocol.CleanupWatchdogFiles(stPath, hbPath);
            AssertTrue(!File.Exists(stPath) && !File.Exists(hbPath), "Expected cleanup to delete both files");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsStore_SanitizesGovernorFloorsAndPersistsGpuClampMHz()
    {
        string path = Path.Combine(Path.GetTempPath(), $"aorus-cfg-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """
            {
              "BasePlanName": "Gaming (3.6GHz Cap)",
              "AcProfile": { "ProcFreqMaxMHz": 2800, "ProcFreqMax1MHz": 3600 },
              "BatteryProfile": { "ProcFreqMaxMHz": 2200, "ProcFreqMax1MHz": 2800 },
              "GovernorClamp": { "ProcFreqMaxMHz": 400, "ProcFreqMax1MHz": 500 },
              "GpuClampMaxMHz": 300,
              "AutoReclaimExternalPlan": true
            }
            """);

            CpuCapConfig loaded = AppSettingsStore.Load(path);
            AssertEqual(WindowsPowerController.MinGovernorClampEcoreMHz, loaded.GovernorClamp.ProcFreqMaxMHz);
            AssertEqual(WindowsPowerController.MinGovernorClampPcoreMHz, loaded.GovernorClamp.ProcFreqMax1MHz);
            AssertEqual(GpuClockController.MinGovernorClampMaxMHz, loaded.GpuClampMaxMHz);

            AppSettingsStore.Save(loaded with { GpuClampMaxMHz = 1425 }, path);
            CpuCapConfig reloaded = AppSettingsStore.Load(path);
            AssertEqual(1425, reloaded.GpuClampMaxMHz);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    private static void SimulatedSensorOverride_BoundaryTempsHoldExactFilteredValues()
    {
        var realEc = new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 45, Fan1Rpm = 2400, Fan2Rpm = 2300 };
        var realGpu = new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 14.0 };
        var realHw = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 50.0, CoreMaxTempC = 50.0, CpuPackagePowerW = 18.0 };

        foreach (int target in new[] { 79, 80, 87, 95 })
        {
            var gov = new TemperatureGovernor();
            var sim = new SimulatedSensorOverride { Enabled = true, CpuTempC = target, GpuTempC = 70 };
            var t0 = new DateTime(2026, 12, 16, 0, 40, 0, DateTimeKind.Utc);
            GovernorEvaluation ev = null!;
            for (int s = 0; s < 12; s++)
            {
                var (gEc, gGpu, gHw) = sim.ApplyForGovernor(realEc, realGpu, realHw, tickIndex: s);
                ev = gov.Evaluate(t0.AddSeconds(s), gEc, gGpu, onAcPower: true, hwinfo: gHw);
            }
            AssertEqual((double)target, ev.Cpu.FilteredTempC, $"Median filter should hold boundary temp {target}C exact");
        }
    }

    private static void WatchdogProtocol_HeartbeatLoopFreshnessGating()
    {
        var now = new DateTime(2026, 12, 16, 1, 0, 0, DateTimeKind.Utc);
        AssertTrue(WatchdogProtocol.IsLoopFreshForHeartbeat(now.Ticks, now, 15.0), "0s age should be fresh");
        AssertTrue(WatchdogProtocol.IsLoopFreshForHeartbeat(now.AddSeconds(-14.9).Ticks, now, 15.0), "14.9s age should be fresh");
        AssertTrue(WatchdogProtocol.IsLoopFreshForHeartbeat(now.AddSeconds(-15.0).Ticks, now, 15.0), "15.0s exact boundary should be fresh");
        AssertTrue(!WatchdogProtocol.IsLoopFreshForHeartbeat(now.AddSeconds(-15.1).Ticks, now, 15.0), "15.1s stall must stop heartbeat");
        AssertTrue(!WatchdogProtocol.IsLoopFreshForHeartbeat(now.AddSeconds(-30.0).Ticks, now, 15.0), "30s stall must stop heartbeat");
        AssertTrue(!WatchdogProtocol.IsLoopFreshForHeartbeat(0, now, 15.0), "uninitialized ticks must be stale");
    }

    private static void Governor_StuckSensorUnderRisingLoadFaults_CpuAndGpu()
    {
        var t0 = new DateTime(2026, 12, 16, 1, 10, 0, DateTimeKind.Utc);

        // 1. CPU flat at 70C while HWiNFO CPU Package temp rises +4.0C (>= 3.0C)
        var g1 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            g1.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 60 + (s % 2), Fan1Rpm = 3200, Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 60 + (s % 2), PowerWatts = 40.0 },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 70.0 + Math.Min(4.0, s * 0.15), CpuPackagePowerW = 35.0 });
        }
        AssertEqual(GovernorState.SensorFault, g1.State, "CPU stuck + HWiNFO temp +4C must fault");

        // 2. CPU flat at 70C while HWiNFO CPU power rises +20W (>= 15W)
        var g2 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            g2.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 60 + (s % 2), Fan1Rpm = 3200, Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 60 + (s % 2), PowerWatts = 40.0 },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 70.5, CpuPackagePowerW = 25.0 + Math.Min(20.0, s * 0.8) });
        }
        AssertEqual(GovernorState.SensorFault, g2.State, "CPU stuck + HWiNFO CPU power +20W must fault");

        // 3. Both CPU and GPU EC flat without HWiNFO while GPU power rises +20W (>= 15W)
        var g3 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            g3.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 62, Fan1Rpm = 3200, Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 62, PowerWatts = 30.0 + Math.Min(20.0, s * 0.8) },
                onAcPower: true);
        }
        AssertEqual(GovernorState.SensorFault, g3.State, "CPU & GPU stuck (no HWiNFO) + GPU power +20W must fault");

        // 4. GPU flat at 68C while GPU power rises +20W (>= 15W)
        var g4 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            g4.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 65 + (s % 2), GpuTempC = 68, Fan1Rpm = 3200, Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 68, PowerWatts = 50.0 + Math.Min(20.0, s * 0.8) },
                onAcPower: true);
        }
        AssertEqual(GovernorState.SensorFault, g4.State, "GPU stuck + GPU power +20W must fault");

        // 5. GPU flat at 68C while HWiNFO GPU Hotspot rises +4C (>= 3C)
        var g5 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            g5.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 65 + (s % 2), GpuTempC = 68, Fan1Rpm = 3200, Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 68, PowerWatts = 70.0 },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 65.5, CpuPackagePowerW = 30.0, GpuHotspotTempC = 75.0 + Math.Min(4.0, s * 0.15) });
        }
        AssertEqual(GovernorState.SensorFault, g5.State, "GPU stuck + HWiNFO Hotspot +4C must fault");

        // 6. Dual-sensor divergence: EC GPU holds higher 70C so rawGpu=70C stays flat while NVML drops/rises >= 3C
        var g6 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            g6.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 65 + (s % 2), GpuTempC = 70, Fan1Rpm = 3200, Fan2Rpm = 3100 },
                new GpuTelemetry { IsAvailable = true, TempC = 62 + (s >= 15 ? 4 : 0), PowerWatts = 70.0 },
                onAcPower: true);
        }
        AssertEqual(GovernorState.SensorFault, g6.State, "GPU EC/NVML internal 4C swing while max is flat must fault");
    }

    private static void Governor_SteadyLoadPlateauDoesNotFault()
    {
        var t0 = new DateTime(2026, 12, 16, 1, 20, 0, DateTimeKind.Utc);

        // Case A: Dead-flat 76/72C and flat 80W for 240s without HWiNFO -> steady state, NO fault
        var govFlat = new TemperatureGovernor();
        for (int s = 0; s <= 240; s++)
        {
            GovernorEvaluation ev = govFlat.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = 72, Fan1Rpm = 4200, Fan2Rpm = 4100 },
                new GpuTelemetry { IsAvailable = true, TempC = 72, PowerWatts = 80.0 },
                onAcPower: true);
            AssertEqual(GovernorState.Normal, ev.State, $"Steady flat plateau at s={s} must not fault: {ev.Reason}");
        }

        // Case B: Steady gaming saturation for 240s with minor jitter (< 15W power, < 3C temp) -> NO fault
        var govJitter = new TemperatureGovernor();
        for (int s = 0; s <= 240; s++)
        {
            GovernorEvaluation ev = govJitter.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = 72, Fan1Rpm = 4200 + (s % 20), Fan2Rpm = 4100 + (s % 15) },
                new GpuTelemetry { IsAvailable = true, TempC = 72, PowerWatts = 78.0 + (s % 6) },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 76.0 + (s % 2) * 0.8, CpuPackagePowerW = 30.0 + (s % 5), GpuHotspotTempC = 82.0 + (s % 2) * 1.1 });
            AssertEqual(GovernorState.Normal, ev.State, $"Steady load jitter plateau at s={s} must not fault: {ev.Reason}");
        }
    }

    private static void Governor_IdlePlateauDoesNotFault()
    {
        var t0 = new DateTime(2026, 12, 16, 1, 30, 0, DateTimeKind.Utc);
        var gov = new TemperatureGovernor();
        for (int s = 0; s <= 240; s++)
        {
            GovernorEvaluation ev = gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 42, Fan1Rpm = 2300, Fan2Rpm = 2200 },
                new GpuTelemetry { IsAvailable = true, TempC = 42, PowerWatts = 6.0 + (s % 4) },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 49.5 + (s % 2) * 0.5, CpuPackagePowerW = 12.0 + (s % 3) });
            AssertEqual(GovernorState.Normal, ev.State, $"Idle plateau at s={s} must not fault: {ev.Reason}");
        }
    }

    private static void Governor_EcoCpuSaturationWithoutHwinfoDoesNotFalseFaultWhenGpuMoves()
    {
        // Mirrors Session 2 Eco CPU saturation (76C flat for 44s) with HWiNFO closed while GPU temp moves +11C / +72W
        var t0 = new DateTime(2026, 12, 16, 1, 40, 0, DateTimeKind.Utc);
        var gov = new TemperatureGovernor();
        for (int s = 0; s <= 45; s++)
        {
            int gpuTemp = 64 + (s % 12);
            GovernorEvaluation ev = gov.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = gpuTemp, Fan1Rpm = 3300, Fan2Rpm = 3150 },
                new GpuTelemetry { IsAvailable = true, TempC = gpuTemp - 1, PowerWatts = 45.0 + (s % 5) * 18.0 },
                onAcPower: true,
                hwinfo: null);
            AssertEqual(GovernorState.Normal, ev.State, $"Eco CPU saturation w/o HWiNFO at s={s} must not fault: {ev.Reason}");
        }
    }

    private static void TestHarnessSecurity_RejectsNonAdminAndUserWritableFolderAndAcceptsAdminOnlyAcl()
    {
        string userDir = Path.Combine(Path.GetTempPath(), $"aorus-acl-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(userDir);
        string userCmd = Path.Combine(userDir, "control.cmd");
        try
        {
            AssertTrue(!TestHarnessSecurity.TryValidateAdminOnlyCommandPath(userCmd, isAdministrator: false, out string nonAdminErr),
                "Non-admin process must be rejected");
            AssertTrue(nonAdminErr.Contains("Administrator", StringComparison.OrdinalIgnoreCase), nonAdminErr);

            AssertTrue(!TestHarnessSecurity.TryValidateAdminOnlyCommandPath(userCmd, isAdministrator: true, out string userAclErr),
                $"User-writable folder must be rejected even as admin: {userAclErr}");

            // Validate pure ACL rules: protected + Administrators & SYSTEM only -> PASS
            var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

            var goodSec = new DirectorySecurity();
            goodSec.SetOwner(adminSid);
            goodSec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            goodSec.AddAccessRule(new FileSystemAccessRule(adminSid, FileSystemRights.FullControl, AccessControlType.Allow));
            goodSec.AddAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl, AccessControlType.Allow));
            AssertTrue(TestHarnessSecurity.ValidateAclRules(
                goodSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                goodSec.AreAccessRulesProtected,
                goodSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "goodDir",
                out string goodErr), $"Expected Admin+SYSTEM ACL to pass, got: {goodErr}");

            // Inheritance still enabled -> REJECT
            var unprotSec = new DirectorySecurity();
            unprotSec.SetOwner(adminSid);
            unprotSec.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            unprotSec.AddAccessRule(new FileSystemAccessRule(adminSid, FileSystemRights.FullControl, AccessControlType.Allow));
            AssertTrue(!TestHarnessSecurity.ValidateAclRules(
                unprotSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                unprotSec.AreAccessRulesProtected,
                unprotSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "unprotDir",
                out _), "Unprotected inheritance must be rejected");

            // Builtin Users Allow ACE -> REJECT
            var usersSec = new DirectorySecurity();
            usersSec.SetOwner(adminSid);
            usersSec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            usersSec.AddAccessRule(new FileSystemAccessRule(adminSid, FileSystemRights.FullControl, AccessControlType.Allow));
            usersSec.AddAccessRule(new FileSystemAccessRule(usersSid, FileSystemRights.Modify, AccessControlType.Allow));
            AssertTrue(!TestHarnessSecurity.ValidateAclRules(
                usersSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                usersSec.AreAccessRulesProtected,
                usersSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "usersDir",
                out string usersErr), "Users Allow ACE must be rejected");
            AssertTrue(usersErr.Contains("non-admin", StringComparison.OrdinalIgnoreCase), usersErr);

            // Non-admin owner -> REJECT
            var badOwnerSec = new DirectorySecurity();
            badOwnerSec.SetOwner(usersSid);
            badOwnerSec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            badOwnerSec.AddAccessRule(new FileSystemAccessRule(adminSid, FileSystemRights.FullControl, AccessControlType.Allow));
            AssertTrue(!TestHarnessSecurity.ValidateAclRules(
                badOwnerSec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                badOwnerSec.AreAccessRulesProtected,
                badOwnerSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "badOwnerDir",
                out _), "Non-admin owner must be rejected");
        }
        finally
        {
            if (Directory.Exists(userDir)) Directory.Delete(userDir, recursive: true);
        }
    }

    private sealed class FakeFailsafeHardwareOps : IFailsafeHardwareOps
    {
        public List<string> Calls { get; } = [];

        public FanWriteResult ReleaseFixedFans()
        {
            Calls.Add("ReleaseFixedFans");
            return new FanWriteResult(true, true, "ReleaseFixedFans", 0, 0, 100, 100, 2500, 2400, "ok");
        }

        public EcFlagWriteResult SetStepFanStatus(bool enable)
        {
            Calls.Add($"SetStepFanStatus({enable})");
            return new EcFlagWriteResult(true, true, "SetStepFanStatus", enable ? (byte)1 : (byte)0, enable ? 1 : 0, "ok");
        }

        public EcFlagWriteResult SetAutoFanStatus(bool enable)
        {
            Calls.Add($"SetAutoFanStatus({enable})");
            return new EcFlagWriteResult(true, true, "SetAutoFanStatus", enable ? (byte)1 : (byte)0, enable ? 1 : 0, "ok");
        }

        public EcFlagWriteResult SetNvThermalTarget(byte value)
        {
            Calls.Add($"SetNvThermalTarget({value})");
            return new EcFlagWriteResult(true, true, "SetNvThermalTarget", value, value, "ok");
        }

        public EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetterValue)
        {
            Calls.Add($"RestoreDynamicBoostToBaseline(getter={baselineGetterValue})");
            return new EcFlagWriteResult(true, true, "SetDynamicBoostStatus", baselineGetterValue, baselineGetterValue, "ok");
        }

        public EcFlagWriteResult SetAIBoostStatus(byte value)
        {
            Calls.Add($"SetAIBoostStatus({value})");
            return new EcFlagWriteResult(true, true, "SetAIBoostStatus", value, value, "ok");
        }

        public (bool Success, string Message) RestoreManagedPlanCaps(Guid managedPlanGuid, CpuFreqCapProfile acCaps, CpuFreqCapProfile dcCaps)
        {
            Calls.Add($"RestoreManagedPlanCaps({managedPlanGuid}, AC={acCaps.ProcFreqMaxMHz}/{acCaps.ProcFreqMax1MHz}, DC={dcCaps.ProcFreqMaxMHz}/{dcCaps.ProcFreqMax1MHz})");
            return (true, "ok");
        }

        public (bool Success, string Message) RestorePowerPlan(Guid originalPlanGuid)
        {
            Calls.Add("RestorePowerPlan");
            return (true, "ok");
        }

        public (bool Success, string Message) ResetGpuClocksAndPowerLimit(WatchdogState? state, string statePath)
        {
            Calls.Add("ResetGpuClocksAndPowerLimit");
            return (true, "ok");
        }

        public (bool Success, string Message) RelaunchAutoPowerPlan(string exePath)
        {
            Calls.Add("RelaunchAutoPowerPlan");
            return (true, "ok");
        }
    }

    private static void WatchdogProtocol_ExtendedStateBakFallbackAndRecoveryCompletedStaleScan()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-wd-ext-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string appState = Path.Combine(dir, "watchdog-state-app-999991.json");
        string appHb = Path.Combine(dir, "watchdog-hb-app-999991.txt");
        string cliState = Path.Combine(dir, "watchdog-state-999992.json");
        string recoveredState = Path.Combine(dir, "watchdog-state-app-999993.json");
        string cleanState = Path.Combine(dir, "watchdog-state-app-999994.json");
        try
        {
            var expected = new WatchdogState
            {
                ParentPid = 999991,
                ParentStartTimeUtc = DateTime.UtcNow.AddMinutes(-5),
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5),
                CleanExit = false,
                WatchdogTriggered = true,
                RecoveryCompleted = false,
                BaselineDynamicBoostStatus = 1,
                BaselineAiBoostStatus = 0,
                FixedFanOverrideOwned = true,
                AutoFanOverrideOwned = true,
                StepFanOverrideOwned = true,
                NvThermalTargetOverrideOwned = true,
                DynamicBoostOverrideOwned = true,
                AiBoostOverrideOwned = true,
                ManagedPlanGuid = "11111111-1111-1111-1111-111111111111",
                CpuClampActive = true,
                NormalAcCaps = new CpuFreqCapProfile(2800, 3600),
                NormalDcCaps = new CpuFreqCapProfile(2200, 2800)
            };
            WatchdogProtocol.SaveState(appState, expected);
            File.WriteAllText(appHb, "ticks");

            AssertTrue(File.Exists(appState + ".bak"), "Expected .bak backup file to be written");
            WatchdogState? roundTrip = WatchdogProtocol.LoadState(appState);
            AssertTrue(roundTrip != null, "Expected round-trip load to succeed");
            AssertEqual(true, roundTrip!.AutoFanOverrideOwned);
            AssertEqual(true, roundTrip.StepFanOverrideOwned);
            AssertEqual(true, roundTrip.NvThermalTargetOverrideOwned);
            AssertEqual(true, roundTrip.DynamicBoostOverrideOwned);
            AssertEqual(true, roundTrip.AiBoostOverrideOwned);
            AssertEqual(1, roundTrip.BaselineDynamicBoostStatus);
            AssertEqual(0, roundTrip.BaselineAiBoostStatus);
            AssertEqual(true, roundTrip.CpuClampActive);
            AssertEqual("11111111-1111-1111-1111-111111111111", roundTrip.ManagedPlanGuid);
            AssertEqual(2800, roundTrip.NormalAcCaps!.ProcFreqMaxMHz);
            AssertEqual(3600, roundTrip.NormalAcCaps!.ProcFreqMax1MHz);
            AssertEqual(2200, roundTrip.NormalDcCaps!.ProcFreqMaxMHz);
            AssertEqual(2800, roundTrip.NormalDcCaps!.ProcFreqMax1MHz);

            // Corrupt primary file -> must recover from .bak
            File.WriteAllText(appState, "{corrupt json");
            WatchdogState? bakLoaded = WatchdogProtocol.LoadState(appState);
            AssertTrue(bakLoaded != null, "Expected .bak fallback recovery");
            AssertEqual(true, bakLoaded!.NvThermalTargetOverrideOwned);

            // CLI unrecovered state -> must be discovered too
            WatchdogProtocol.SaveState(cliState, new WatchdogState
            {
                ParentPid = 999992,
                ParentStartTimeUtc = DateTime.UtcNow.AddMinutes(-5),
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5),
                CleanExit = false,
                WatchdogTriggered = false,
                RecoveryCompleted = false,
                StepFanOverrideOwned = true
            });

            // Recovered state -> must be excluded
            WatchdogProtocol.SaveState(recoveredState, new WatchdogState
            {
                ParentPid = 999993,
                ParentStartTimeUtc = DateTime.UtcNow.AddMinutes(-5),
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5),
                CleanExit = false,
                WatchdogTriggered = true,
                RecoveryCompleted = true
            });

            // CleanExit state -> must be excluded
            WatchdogProtocol.SaveState(cleanState, new WatchdogState
            {
                ParentPid = 999994,
                ParentStartTimeUtc = DateTime.UtcNow.AddMinutes(-5),
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5),
                CleanExit = true
            });

            var stale = WatchdogProtocol.FindStaleUnrecoveredStates(dir, Environment.ProcessId);
            AssertEqual(2, stale.Count, "Expected both app and CLI unrecovered states");
            AssertTrue(stale.Any(s => s.StatePath == appState), "Expected WatchdogTriggered=true, RecoveryCompleted=false to be recovered");
            AssertTrue(stale.Any(s => s.StatePath == cliState), "Expected CLI watchdog-state-*.json to be recovered");

            WatchdogProtocol.CleanupWatchdogFiles(appState, appHb);
            AssertTrue(!File.Exists(appState) && !File.Exists(appState + ".bak") && !File.Exists(appHb),
                "CleanupWatchdogFiles must remove .json, .json.bak, and heartbeat file");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void GigabyteWmiWriter_EcFlagValidationRejectsOutOfRangeValues()
    {
        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();

        foreach (var (name, invoke) in new (string, Action)[]
        {
            ("SetNvThermalTarget", () => _ = writer.SetNvThermalTarget(2, reader)),
            ("SetDynamicBoostStatus", () => _ = writer.SetDynamicBoostStatus(2, reader)),
            ("SetAIBoostStatus", () => _ = writer.SetAIBoostStatus(2, reader))
        })
        {
            bool threw = false;
            try
            {
                invoke();
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            AssertTrue(threw, $"{name}(2) must throw ArgumentOutOfRangeException");
        }
    }

    private static void HardwareFailsafeRestorer_SafeEcRestoreOrderAndOwnership()
    {
        static string[] RunCase(WatchdogState? state, out bool allOk)
        {
            var ops = new FakeFailsafeHardwareOps();
            var res = HardwareFailsafeRestorer.Restore(state, Path.Combine(Path.GetTempPath(), "dummy-state.json"), ops, _ => { });
            allOk = res.AllSucceeded;
            return ops.Calls.ToArray();
        }

        // Case A: All flags owned, BaselineStepFanStatus = 0
        string[] caseA = RunCase(new WatchdogState
        {
            ParentPid = 1,
            CreatedUtc = DateTime.UtcNow,
            FixedFanOverrideOwned = true,
            StepFanOverrideOwned = true,
            AutoFanOverrideOwned = true,
            NvThermalTargetOverrideOwned = true,
            DynamicBoostOverrideOwned = true,
            AiBoostOverrideOwned = true,
            BaselineStepFanStatus = 0,
            BaselineAutoFanStatus = 1,
            BaselineNvThermalTarget = 1,
            BaselineDynamicBoostStatus = 0,
            BaselineAiBoostStatus = 1,
            OriginalPowerPlanGuid = Guid.NewGuid().ToString(),
            PausedAutoPowerPlanPath = @"C:\dummy\AutoPowerPlan.exe"
        }, out bool okA);
        AssertTrue(okA, "Case A should succeed");
        AssertEqual(string.Join(" -> ", new[]
        {
            "ReleaseFixedFans",
            "SetStepFanStatus(False)",
            "SetAutoFanStatus(True)",
            "SetNvThermalTarget(1)",
            "RestoreDynamicBoostToBaseline(getter=0)",
            "SetAIBoostStatus(1)",
            "RestorePowerPlan",
            "ResetGpuClocksAndPowerLimit",
            "RelaunchAutoPowerPlan"
        }), string.Join(" -> ", caseA), "Case A exact restore order");

        // Case B: Single-flag isolation (ONLY AutoFanOverrideOwned)
        string[] caseB = RunCase(new WatchdogState
        {
            ParentPid = 1,
            CreatedUtc = DateTime.UtcNow,
            AutoFanOverrideOwned = true,
            BaselineAutoFanStatus = 0,
            BaselineFixedFanStatus = 0
        }, out bool okB);
        AssertTrue(okB, "Case B should succeed");
        AssertTrue(caseB.Contains("SetAutoFanStatus(False)"), "Case B must restore AutoFan");
        AssertTrue(!caseB.Contains("ReleaseFixedFans"), "Case B must not call ReleaseFixedFans");
        AssertTrue(!caseB.Any(c => c.StartsWith("SetStepFanStatus", StringComparison.Ordinal)), "Case B must not touch StepFan");
        AssertTrue(!caseB.Any(c => c.StartsWith("SetNvThermalTarget", StringComparison.Ordinal)), "Case B must not touch NvThermalTarget");

        // Case C: External Turbo preservation
        string[] caseC = RunCase(new WatchdogState
        {
            ParentPid = 1,
            CreatedUtc = DateTime.UtcNow,
            BaselineFixedFanStatus = 1,
            FixedFanOverrideOwned = false
        }, out bool okC);
        AssertTrue(okC, "Case C should succeed");
        AssertTrue(!caseC.Contains("ReleaseFixedFans"), "Case C must skip ReleaseFixedFans to preserve external Turbo");

        // Case D: Legacy state (no specific ownership flags set, BaselineFixedFanStatus = 0)
        string[] caseD = RunCase(new WatchdogState
        {
            ParentPid = 1,
            CreatedUtc = DateTime.UtcNow,
            BaselineFixedFanStatus = 0
        }, out bool okD);
        AssertTrue(okD, "Case D should succeed");
        AssertTrue(caseD.Contains("ReleaseFixedFans"), "Case D legacy state must call ReleaseFixedFans");

        // Case E: Corrupt/null WatchdogState -> failsafe ReleaseFixedFans + SetStepFanStatus(False)
        string[] caseE = RunCase(null, out bool okE);
        AssertTrue(okE, "Case E should succeed");
        AssertEqual(string.Join(" -> ", new[]
        {
            "ReleaseFixedFans",
            "SetStepFanStatus(False)",
            "ResetGpuClocksAndPowerLimit"
        }), string.Join(" -> ", caseE), "Case E null-state failsafe order");

        // Case F: StepFanOverrideOwned with BaselineStepFanStatus = 1 restores other EC flags BEFORE SetStepFanStatus(True)
        string[] caseF = RunCase(new WatchdogState
        {
            ParentPid = 1,
            CreatedUtc = DateTime.UtcNow,
            StepFanOverrideOwned = true,
            BaselineStepFanStatus = 1,
            AutoFanOverrideOwned = true,
            BaselineAutoFanStatus = 1
        }, out bool okF);
        AssertTrue(okF, "Case F should succeed");
        int autoIdx = Array.IndexOf(caseF, "SetAutoFanStatus(True)");
        int stepIdx = Array.IndexOf(caseF, "SetStepFanStatus(True)");
        AssertTrue(autoIdx >= 0 && stepIdx > autoIdx, "Case F must restore AutoFan before re-enabling StepFan(True)");
    }

    private static void TelemetrySanity_FiltersStallTachUnderflowRpmAtZeroDuty()
    {
        AssertEqual<int?>(null, TelemetrySanity.SanitizeFanRpm(7000, 0), "7000 RPM at duty=0 must be filtered");
        AssertEqual<int?>(null, TelemetrySanity.SanitizeFanRpm(6800, 0), "6800 RPM at duty=0 must be filtered");
        AssertEqual<int?>(6799, TelemetrySanity.SanitizeFanRpm(6799, 0), "6799 RPM at duty=0 stays valid");
        AssertEqual<int?>(7000, TelemetrySanity.SanitizeFanRpm(7000, 229), "7000 RPM at duty=229 stays valid");
        AssertEqual<int?>(0, TelemetrySanity.SanitizeFanRpm(0, 0), "0 RPM at duty=0 stays valid");
        AssertEqual<int?>(1844, TelemetrySanity.SanitizeFanRpm(1844, 57), "1844 RPM at duty=57 stays valid");
        AssertEqual<int?>(null, TelemetrySanity.SanitizeFanRpm(-1, 57), "Negative RPM must be filtered");
    }

    private static void AcBatteryDrainTracker_IgnoresChargeStop80SignFlipAndDetectsRealDrain()
    {
        var t0 = new DateTime(2026, 12, 17, 16, 8, 0, DateTimeKind.Utc);

        // 1. Phase D ChargeStop-80% sign-flip (-32W for 480s, 15 mWh jitter) -> NOT confirmed drain, suspected sign-flip
        var signFlipTracker = new AcBatteryDrainTracker();
        AcBatteryDrainState lastFlip = null!;
        for (int s = 0; s <= 480; s += 10)
        {
            int rem = s < 240 ? 63687 : 63672;
            lastFlip = signFlipTracker.Update(t0.AddSeconds(s), true, -32.0, rem);
            AssertTrue(!lastFlip.IsConfirmedDrain, $"Sign-flip at s={s} must not confirm AC drain");
        }
        AssertTrue(lastFlip.IsSuspectedSignFlip, "Sustained negative rate with flat mWh should flag suspected sign-flip");

        // 2. Brief -77.5W 2s pulse -> NOT confirmed drain
        var pulseTracker = new AcBatteryDrainTracker();
        AssertTrue(!pulseTracker.Update(t0, true, -77.5, 63718).IsConfirmedDrain, "Pulse t=0 must not confirm drain");
        AssertTrue(!pulseTracker.Update(t0.AddSeconds(2), true, -77.5, 63718).IsConfirmedDrain, "Pulse t=2s must not confirm drain");

        // 3. Real sustained AC drain (-18W for 35s, 175 mWh drop) -> CONFIRMED drain
        var realTracker = new AcBatteryDrainTracker();
        AcBatteryDrainState realEnd = null!;
        for (int s = 0; s <= 35; s += 5)
            realEnd = realTracker.Update(t0.AddSeconds(s), true, -18.0, 63700 - s * 5);
        AssertTrue(realEnd.IsConfirmedDrain, "Sustained -18W with 175 mWh drop must confirm AC drain");

        // 4. Heavy AC drain (-50W for 12s, 160 mWh drop) -> CONFIRMED drain
        var heavyTracker = new AcBatteryDrainTracker();
        AssertTrue(!heavyTracker.Update(t0, true, -50.0, 63700).IsConfirmedDrain, "Heavy drain t=0 must not confirm immediately");
        AssertTrue(heavyTracker.Update(t0.AddSeconds(12), true, -50.0, 63540).IsConfirmedDrain, "Heavy 160 mWh drop in 12s must confirm");

        // 5. Rising capacity on negative rate resets anchor -> NOT confirmed drain
        var risingTracker = new AcBatteryDrainTracker();
        AssertTrue(!risingTracker.Update(t0, true, -30.0, 63680).IsConfirmedDrain, "Rising anchor t=0 must not confirm");
        AssertTrue(!risingTracker.Update(t0.AddSeconds(20), true, -30.0, 63720).IsConfirmedDrain, "Rising capacity must reset anchor");
        AssertTrue(!risingTracker.Update(t0.AddSeconds(30), true, -30.0, 63700).IsConfirmedDrain, "Drop after anchor reset <60 mWh/20s must not confirm");

        // 6. SessionAnalyzer on synthetic Phase D ChargeStop-80% CSV (even with legacy ac_battery_drain=1)
        string tempCsv = Path.Combine(Path.GetTempPath(), $"aorus-signflip-{Guid.NewGuid():N}.csv");
        try
        {
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tempCsv, trackSessionMarker: false);
                var startLocal = new DateTime(2026, 12, 17, 21, 8, 14);
                for (int s = 0; s <= 360; s += 5)
                {
                    logger.Write(new TelemetrySnapshot
                    {
                        TimestampUtc = startLocal.AddSeconds(s).ToUniversalTime(),
                        TimestampLocal = startLocal.AddSeconds(s),
                        Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 72, GpuTempC = 70, Fan1Rpm = 4400, Fan2Rpm = 4200, CpuFanDutyRaw = 141, GpuFanDutyRaw = 141 },
                        Gpu = new GpuTelemetry { IsAvailable = true, TempC = 70, PowerWatts = 80.0 },
                        Power = new PowerPlanTelemetry { OnAcPower = true, BatteryRateWatts = -31.8, BatteryRemainingMWh = s < 180 ? 63687 : 63672, IsDrainingOnAc = true }
                    });
                }
            }

            SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(tempCsv);
            AssertEqual(0.0, rep.BatteryDrainOnAcSeconds, "ChargeStop-80% sign-flip CSV must report 0s confirmed AC drain");
            AssertTrue(rep.SuspectedBatterySignFlipSeconds >= 300.0, $"Expected >=300s suspected sign-flip, got {rep.SuspectedBatterySignFlipSeconds}");
            AssertTrue(!rep.ThresholdProposals.Any(p => p.Contains("AC Battery Drain", StringComparison.Ordinal)),
                "Sign-flip must not emit AC Battery Drain threshold proposal");
        }
        finally
        {
            if (File.Exists(tempCsv)) File.Delete(tempCsv);
        }
    }

    private static void Governor_NoHwinfoCpuFanDutyCrossCheck_FaultsWhenDecoupledAndIgnoresModeChangeOrGpuLoad()
    {
        var t0 = new DateTime(2026, 12, 19, 3, 10, 0, DateTimeKind.Utc);

        // Case 1: True CPU stuck without HWiNFO (GPU decoupled, Normal mode stable, duty rises +28) -> SensorFault
        var g1 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            int duty = 68 + Math.Min(28, s);
            g1.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 62, GpuTempC = 45, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 6.0 },
                onAcPower: true,
                hwinfo: null);
        }
        AssertEqual(GovernorState.SensorFault, g1.State, "Decoupled CPU stuck + fan duty rise +28 must fault");

        // Case 2: Downward cooldown (duty drops 120 -> 70) -> Normal
        var g2 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            int duty = 120 - Math.Min(50, s * 2);
            g2.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 62, GpuTempC = 45, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 6.0 },
                onAcPower: true,
                hwinfo: null);
        }
        AssertEqual(GovernorState.Normal, g2.State, "Downward fan duty cooldown must not fault");

        // Case 3: EC mode change (StepFanStatus 0 -> 1 jumping duty 75 -> 115) -> Normal
        var g3 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            int step = s >= 20 ? 1 : 0;
            int duty = s >= 20 ? 115 : 75;
            g3.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 62, GpuTempC = 45, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = step, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 6.0 },
                onAcPower: true,
                hwinfo: null);
        }
        AssertEqual(GovernorState.Normal, g3.State, "EC mode switch jumping duty must not fault");

        // Case 4: Fixed fan mode (FixedFanStatus = 1, duty jumps 80 -> 229) -> Normal
        var g4 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            int duty = s >= 5 ? 229 : 80;
            g4.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 62, GpuTempC = 45, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 1, StepFanStatus = 0, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 6.0 },
                onAcPower: true,
                hwinfo: null);
        }
        AssertEqual(GovernorState.Normal, g4.State, "Fixed fan mode jump must not fault");

        // Case 5: GPU-driven shared fan ramp (GPU climbs 68 -> 76C / 50 -> 80W driving duty 95 -> 141) -> Normal
        var g5 = new TemperatureGovernor();
        for (int s = 0; s <= 30; s++)
        {
            int gpuT = 68 + Math.Min(8, s / 3);
            int duty = 95 + Math.Min(46, s * 2);
            g5.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 76, GpuTempC = gpuT, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = gpuT, PowerWatts = 50.0 + s },
                onAcPower: true,
                hwinfo: null);
        }
        AssertEqual(GovernorState.Normal, g5.State, "GPU-driven shared fan ramp must not false-fault CPU");
    }

    private static void Governor_DoesNotFalseFaultOnSteadyClampedPlateauWithDtsWobbleOrStaleGpuTransition()
    {
        var t0 = new DateTime(2026, 12, 17, 16, 8, 10, DateTimeKind.Utc);

        // Case A: DTS ±1.5C wobble (3.0C peak-to-peak) with HWiNFO under steady 35W PL1 gaming -> Normal
        var gA = new TemperatureGovernor();
        for (int s = 0; s <= 45; s++)
        {
            double pkgTemp = s < 15 ? 74.0 : (s < 30 ? 72.0 : 71.0);
            double pkgPower = 34.0 + (s % 4);
            GovernorEvaluation ev = gA.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 73, GpuTempC = 71, Fan1Rpm = 6600, Fan2Rpm = 6200, CpuFanDutyRaw = 229, GpuFanDutyRaw = 229, FixedFanStatus = 1 },
                new GpuTelemetry { IsAvailable = true, TempC = 69, PowerWatts = 74.0 },
                onAcPower: true,
                hwinfo: new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = pkgTemp, CpuPackagePowerW = pkgPower });
            AssertEqual(GovernorState.Normal, ev.State, $"DTS 3.0C wobble at s={s} must not false-fault: {ev.Reason}");
        }

        // Case B: Stale GPU transition before both-flat overlap (no HWiNFO) -> Normal
        var gB = new TemperatureGovernor();
        for (int s = 0; s <= 90; s++)
        {
            int gpuEc = s <= 30 ? (55 + s / 6) : 60;
            int gpuNv = s <= 30 ? (53 + s / 6) : 58;
            double gpuPwr = s <= 30 ? (36.0 + s * 0.5) : (46.0 + (s % 5));
            GovernorEvaluation ev = gB.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 67, GpuTempC = gpuEc, Fan1Rpm = 6600, Fan2Rpm = 6200, CpuFanDutyRaw = 229, GpuFanDutyRaw = 229, FixedFanStatus = 1 },
                new GpuTelemetry { IsAvailable = true, TempC = gpuNv, PowerWatts = gpuPwr },
                onAcPower: true,
                hwinfo: null);
            AssertEqual(GovernorState.Normal, ev.State, $"Stale pre-overlap GPU transition at s={s} must not false-fault: {ev.Reason}");
        }
    }

    private static void Governor_DoesNotEscalateWarningToClampBelowWarnThreshold()
    {
        var t0 = new DateTime(2026, 12, 17, 16, 2, 55, DateTimeKind.Utc);

        // Case A: Exact Phase D bounce (Warning at 82C -> cools to 75C -> bounces 75..77C at +0.3C/s, still < 80C) -> must stay Warning, then release after 30s < 75C
        var gA = new TemperatureGovernor();
        for (int s = 0; s < 3; s++)
            EvalAt(gA, t0, s, 79, 82, 91.0);
        AssertEqual(GovernorState.Warning, gA.State, "82C GPU must enter Warning");

        int[] bounce = [78, 76, 75, 75, 75, 75, 76, 76, 76, 77, 77, 77, 78, 78, 78];
        for (int i = 0; i < bounce.Length; i++)
        {
            GovernorEvaluation ev = EvalAt(gA, t0, 3 + i, 77, bounce[i], 80.0);
            AssertEqual(GovernorState.Warning, ev.State, $"Below-warn GPU bounce ({bounce[i]}C) at t={3 + i}s must not escalate to Clamp: {ev.Reason}");
        }

        for (int s = 18; s <= 52; s++)
            EvalAt(gA, t0, s, 73, 71 + (s % 2), 70.0);
        AssertEqual(GovernorState.Normal, gA.State, "Should release cleanly to Normal after 30s below 75C");

        // Case B: True rising Warning at or above GpuWarnC (81 -> 84C at +0.3C/s for > 10s) -> MUST still escalate to Clamp
        var gB = new TemperatureGovernor();
        for (int s = 0; s < 3; s++)
            EvalAt(gB, t0, s, 75, 81, 90.0);
        AssertEqual(GovernorState.Warning, gB.State, "81C GPU must enter Warning");

        GovernorEvaluation lastB = null!;
        for (int s = 3; s <= 16; s++)
        {
            int gpu = Math.Min(84, 80 + (s - 1) / 3);
            lastB = EvalAt(gB, t0, s, 75, gpu, 95.0);
        }
        AssertEqual(GovernorState.Clamp, lastB.State, "Rising GPU >= 80C for >10s after Warning must still escalate to Clamp");
    }

    private static void GigabyteWmiWriter_PolarityAndGetterSourceOfTruthRestoreFallback()
    {
        // Polarity map verification
        AssertEqual(true, GigabyteWmiWriter.IsGetterInverted("SetDynamicBoostStatus"));
        AssertEqual((byte)1, GigabyteWmiWriter.ToSetterArg("SetDynamicBoostStatus", 0));
        AssertEqual((byte)0, GigabyteWmiWriter.ToSetterArg("SetDynamicBoostStatus", 1));
        AssertEqual((byte)0, GigabyteWmiWriter.ToExpectedGetter("SetDynamicBoostStatus", 1));
        AssertEqual((byte)1, GigabyteWmiWriter.ToExpectedGetter("SetDynamicBoostStatus", 0));

        AssertEqual(false, GigabyteWmiWriter.IsGetterInverted("SetAutoFanStatus"));
        AssertEqual(false, GigabyteWmiWriter.IsGetterInverted("SetStepFanStatus"));
        AssertEqual(false, GigabyteWmiWriter.IsGetterInverted("SetNvThermalTarget"));
        AssertEqual(false, GigabyteWmiWriter.IsGetterInverted("SetAIBoostStatus"));
        AssertEqual((byte)1, GigabyteWmiWriter.ToSetterArg("SetAIBoostStatus", 1));

        // Case 1: Getter already equals baseline -> 0 writes
        var w1 = new List<byte>();
        EcFlagWriteResult r1 = GigabyteWmiWriter.RestoreBinaryFlagWithFallback("SetDynamicBoostStatus", 0, true, () => 0, w1.Add, _ => { });
        AssertTrue(r1.Success && r1.Verified, "Already-matching getter must verify");
        AssertEqual(0, w1.Count, "Must not write when getter already matches baseline");

        // Case 2: Inverted SetDynamicBoostStatus restoring getter 1 -> 0 writes setter 1 first
        int g2 = 1;
        var w2 = new List<byte>();
        EcFlagWriteResult r2 = GigabyteWmiWriter.RestoreBinaryFlagWithFallback("SetDynamicBoostStatus", 0, true, () => g2, arg => { w2.Add(arg); g2 = 1 - arg; }, _ => { });
        AssertTrue(r2.Success && r2.Verified, "Inverted primary restore must verify");
        AssertEqual(1, w2.Count);
        AssertEqual((byte)1, w2[0]);
        AssertEqual(0, g2);

        // Case 3: Primary setter does not achieve baseline getter -> tries opposite value and succeeds
        int g3 = 1;
        var w3 = new List<byte>();
        EcFlagWriteResult r3 = GigabyteWmiWriter.RestoreBinaryFlagWithFallback("SetNvThermalTarget", 0, false, () => g3, arg => { w3.Add(arg); g3 = 1 - arg; }, _ => { });
        AssertTrue(r3.Success && r3.Verified, "Opposite-value fallback must verify");
        AssertEqual(2, w3.Count);
        AssertEqual((byte)0, w3[0]);
        AssertEqual((byte)1, w3[1]);
        AssertEqual(0, g3);

        // Case 4: Neither setter changes getter -> returns Verified=false after trying both
        var w4 = new List<byte>();
        EcFlagWriteResult r4 = GigabyteWmiWriter.RestoreBinaryFlagWithFallback("SetDynamicBoostStatus", 0, true, () => 1, w4.Add, _ => { });
        AssertTrue(r4.Success && !r4.Verified, "Stuck getter must report Verified=false");
        AssertEqual(2, w4.Count);
    }

    private static void ThermalGuard_UsesMaxOfEcAndNvmlGpuAndMaxOfCpuSourcesAndHotspot()
    {
        // 1. GPU max(EC, NVML): Phase D 21:02:58 exact inputs (EC=82, NVML=76/79) -> Cutoff at GpuCutoffC=82
        var gGpu = new ThermalGuard { CpuWarnC = 84, CpuCutoffC = 88, GpuWarnC = 79, GpuCutoffC = 82, ConsecutiveSamplesRequired = 2 };
        var s1 = gGpu.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 79, GpuTempC = 82 }, new GpuTelemetry { IsAvailable = true, TempC = 76 });
        AssertEqual(GuardState.Warning, s1.State, "First 82C EC sample should debounce as Warning");
        var s2 = gGpu.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 79, GpuTempC = 82 }, new GpuTelemetry { IsAvailable = true, TempC = 79 });
        AssertEqual(GuardState.Cutoff, s2.State, "Second 82C EC sample (NVML=79) must trip Cutoff via max(EC, NVML)");

        // 2. CPU max(EC, HWiNFO Pkg): EC=84, HWiNFO Pkg=88.2 -> Cutoff at CpuCutoffC=88
        var gPkg = new ThermalGuard { CpuWarnC = 84, CpuCutoffC = 88, GpuWarnC = 79, GpuCutoffC = 82, ConsecutiveSamplesRequired = 2 };
        gPkg.Evaluate(
            new EcTelemetry { IsAvailable = true, CpuTempC = 84, GpuTempC = 70 },
            new GpuTelemetry { IsAvailable = true, TempC = 68 },
            new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 88.2 });
        var pkgCut = gPkg.Evaluate(
            new EcTelemetry { IsAvailable = true, CpuTempC = 84, GpuTempC = 70 },
            new GpuTelemetry { IsAvailable = true, TempC = 68 },
            new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 88.2 });
        AssertEqual(GuardState.Cutoff, pkgCut.State, "HWiNFO CPU Package >= 88C must trip Cutoff even when EC=84C");

        // 3. CPU max(EC, HWiNFO CoreMax): EC=84, CoreMax=89.0 -> Cutoff at CpuCutoffC=88
        var gCore = new ThermalGuard { CpuWarnC = 84, CpuCutoffC = 88, GpuWarnC = 79, GpuCutoffC = 82, ConsecutiveSamplesRequired = 2 };
        gCore.Evaluate(
            new EcTelemetry { IsAvailable = true, CpuTempC = 84, GpuTempC = 70 },
            new GpuTelemetry { IsAvailable = true, TempC = 68 },
            new HwinfoTelemetry { IsAvailable = true, CoreMaxTempC = 89.0 });
        var coreCut = gCore.Evaluate(
            new EcTelemetry { IsAvailable = true, CpuTempC = 84, GpuTempC = 70 },
            new GpuTelemetry { IsAvailable = true, TempC = 68 },
            new HwinfoTelemetry { IsAvailable = true, CoreMaxTempC = 89.0 });
        AssertEqual(GuardState.Cutoff, coreCut.State, "HWiNFO Core Max >= 88C must trip Cutoff even when EC=84C");

        // 4. Optional GPU Hotspot cutoff (98C)
        var gHot = new ThermalGuard { CpuWarnC = 84, CpuCutoffC = 88, GpuWarnC = 79, GpuCutoffC = 82, GpuHotspotCutoffC = 98, ConsecutiveSamplesRequired = 2 };
        gHot.Evaluate(
            new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 75 },
            new GpuTelemetry { IsAvailable = true, TempC = 74 },
            new HwinfoTelemetry { IsAvailable = true, GpuHotspotTempC = 98.5 });
        var hotCut = gHot.Evaluate(
            new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 75 },
            new GpuTelemetry { IsAvailable = true, TempC = 74 },
            new HwinfoTelemetry { IsAvailable = true, GpuHotspotTempC = 98.5 });
        AssertEqual(GuardState.Cutoff, hotCut.State, "GPU Hotspot >= 98C must trip Cutoff");
        AssertTrue(hotCut.Message.Contains("Hotspot", StringComparison.OrdinalIgnoreCase), $"Expected Hotspot reason, got {hotCut.Message}");
    }

    private static void GpuSweepAnalyzer_FiltersActiveRowsAndComputesHeatDrift()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-sweep-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string WriteRun(string name, double activeWatts, double gpuEc, double hot)
            {
                string path = Path.Combine(dir, name);
                using var logger = new CsvTelemetryLogger();
                logger.Start(path, trackSessionMarker: false);
                var t0 = new DateTime(2026, 12, 19, 4, 0, 0);
                // 3 idle menu rows (must be excluded by active-row filter)
                for (int i = 0; i < 3; i++)
                {
                    logger.Write(new TelemetrySnapshot
                    {
                        TimestampUtc = t0.AddSeconds(i).ToUniversalTime(),
                        TimestampLocal = t0.AddSeconds(i),
                        Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 55, GpuTempC = 45, Fan1Rpm = 6500, Fan2Rpm = 6200, CpuFanDutyRaw = 229, GpuFanDutyRaw = 229 },
                        Gpu = new GpuTelemetry { IsAvailable = true, TempC = 44, PowerWatts = 12.0, EnforcedPowerLimitWatts = 120.0, GraphicsClockMHz = 210, GpuUtilPct = 5 },
                        Hwinfo = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 55, GpuHotspotTempC = 50 }
                    });
                }
                // 6 active benchmark rows
                for (int i = 3; i < 9; i++)
                {
                    logger.Write(new TelemetrySnapshot
                    {
                        TimestampUtc = t0.AddSeconds(i).ToUniversalTime(),
                        TimestampLocal = t0.AddSeconds(i),
                        Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 74, GpuTempC = (int)gpuEc, Fan1Rpm = 6600, Fan2Rpm = 6200, CpuFanDutyRaw = 229, GpuFanDutyRaw = 229 },
                        Gpu = new GpuTelemetry { IsAvailable = true, TempC = (int)gpuEc - 2, PowerWatts = activeWatts, EnforcedPowerLimitWatts = activeWatts > 95 ? 120.0 : 95.0, GraphicsClockMHz = 2400, GpuUtilPct = 98 },
                        Hwinfo = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 74, GpuHotspotTempC = hot }
                    });
                }
                return path;
            }

            string r1Csv = WriteRun("r1.csv", 90.0, 74, 80.0);
            string r2Csv = WriteRun("r2.csv", 80.0, 70, 75.0);
            string r6Csv = WriteRun("r6.csv", 90.0, 76, 82.0);

            GpuSweepRunSummary s1 = GpuSweepAnalyzer.AnalyzeRunCsv(GpuSweepAnalyzer.DefaultRuns[0], r1Csv, 100.0, 80.0, 120.0, false, null);
            GpuSweepRunSummary s2 = GpuSweepAnalyzer.AnalyzeRunCsv(GpuSweepAnalyzer.DefaultRuns[1], r2Csv, 94.0, 75.0, 112.0, false, null);
            GpuSweepRunSummary s6 = GpuSweepAnalyzer.AnalyzeRunCsv(GpuSweepAnalyzer.DefaultRuns[5], r6Csv, 98.5, 78.0, 118.0, false, null);

            AssertEqual(9, s1.TotalRows);
            AssertEqual(6, s1.ActiveRows, "Idle menu rows must be excluded");
            AssertEqual(90.0, s1.AvgGpuPowerW, "Menu 12W rows must not dilute 90W benchmark average");

            string md = GpuSweepAnalyzer.FormatMarkdownReport([s1, s2, s6]);
            AssertTrue(md.Contains("Heat Drift Check (Run 6 vs Run 1)", StringComparison.Ordinal), "Expected heat drift section");
            AssertTrue(md.Contains("-1.5", StringComparison.Ordinal), "Expected -1.5 FPS drift");
            AssertTrue(md.Contains("+2.0 °C", StringComparison.Ordinal), "Expected +2.0 C drift");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsV2_DefaultsHaveEfficiencyProvisionalLabelsAndNoUniversalFpsPct()
    {
        string[] enumNames = Enum.GetNames<PowerProfileId>();
        AssertEqual(4, enumNames.Length, "Expected exactly 4 power profiles");
        AssertTrue(!enumNames.Contains("Eco", StringComparer.OrdinalIgnoreCase), "PowerProfileId must not contain Eco");
        AssertTrue(enumNames.Contains(nameof(PowerProfileId.Efficiency)), "PowerProfileId must contain Efficiency");

        AppSettingsV2 def = AppSettingsV2.CreateDefault();
        AssertEqual(2, def.SchemaVersion);
        AssertEqual(PowerProfileId.Performance, def.SelectedPowerProfile);
        AssertEqual(FanProfileMode.Normal, def.SelectedFanProfile);
        AssertEqual(false, def.PerformanceDisableDynamicBoost);
        AssertEqual(false, def.GovernorActionsArmed);

        AssertEqual<int?>(null, def.GetProfile(PowerProfileId.Performance).GpuMaxClockMHz);
        AssertEqual<int?>(2100, def.GetProfile(PowerProfileId.Balanced).GpuMaxClockMHz);
        AssertEqual<int?>(1800, def.GetProfile(PowerProfileId.Cool).GpuMaxClockMHz);
        AssertEqual<int?>(1500, def.GetProfile(PowerProfileId.Efficiency).GpuMaxClockMHz);

        AssertTrue(def.GetProfile(PowerProfileId.Performance).AllowDynamicBoostOffToggle, "Performance must allow DynamicBoostOff toggle");
        AssertTrue(!def.GetProfile(PowerProfileId.Balanced).AllowDynamicBoostOffToggle, "Balanced must not expose DynamicBoostOff toggle");
        AssertTrue(!def.GetProfile(PowerProfileId.Cool).AllowDynamicBoostOffToggle, "Cool must not expose DynamicBoostOff toggle");
        AssertTrue(!def.GetProfile(PowerProfileId.Efficiency).AllowDynamicBoostOffToggle, "Efficiency must not expose DynamicBoostOff toggle");

        AssertEqual(false, def.GetProfile(PowerProfileId.Performance).AcCpuCapsProvisional);
        AssertEqual(false, def.GetProfile(PowerProfileId.Balanced).AcCpuCapsProvisional);
        AssertEqual(true, def.GetProfile(PowerProfileId.Cool).AcCpuCapsProvisional);
        AssertEqual(true, def.GetProfile(PowerProfileId.Efficiency).AcCpuCapsProvisional);

        foreach (PowerProfileId id in Enum.GetValues<PowerProfileId>())
        {
            PowerProfileSpec p = def.GetProfile(id);
            AssertTrue(!p.DisplayName.Contains("Eco", StringComparison.OrdinalIgnoreCase), $"DisplayName for {id} must not use Eco");
            AssertTrue(p.GpuValuesMeasured, $"{id} GPU values must be marked measured");
            AssertTrue(p.BatteryCapsProvisional, $"{id} battery caps must be marked provisional");
            AssertTrue(!string.IsNullOrWhiteSpace(p.ProvisionalNote), $"{id} must include a ProvisionalNote");
            AssertTrue(!p.ThermalSummary.Contains("140 W", StringComparison.OrdinalIgnoreCase), $"{id} ThermalSummary must not mention 140 W");
            AssertTrue(!p.ThermalSummary.Contains("% FPS", StringComparison.OrdinalIgnoreCase) && !p.ThermalSummary.Contains("FPS %", StringComparison.OrdinalIgnoreCase), $"{id} ThermalSummary must not show universal FPS percentages");
            if (p.ThermalSummary.Contains("FPS", StringComparison.OrdinalIgnoreCase))
                AssertTrue(p.ThermalSummary.Contains("Cyberpunk benchmark", StringComparison.OrdinalIgnoreCase), $"{id} ThermalSummary FPS must be labeled as Cyberpunk benchmark");
            if (!string.IsNullOrEmpty(p.BenchmarkReferenceNote))
            {
                AssertTrue(!p.BenchmarkReferenceNote.Contains("140 W", StringComparison.OrdinalIgnoreCase), $"{id} BenchmarkReferenceNote must not mention 140 W");
                AssertTrue(!p.BenchmarkReferenceNote.Contains("% FPS", StringComparison.OrdinalIgnoreCase) && !p.BenchmarkReferenceNote.Contains("FPS %", StringComparison.OrdinalIgnoreCase), $"{id} BenchmarkReferenceNote must not show universal FPS percentages");
                if (p.BenchmarkReferenceNote.Contains("FPS", StringComparison.OrdinalIgnoreCase))
                    AssertTrue(p.BenchmarkReferenceNote.Contains("Cyberpunk benchmark", StringComparison.OrdinalIgnoreCase), $"{id} BenchmarkReferenceNote FPS must be labeled as Cyberpunk benchmark");
            }
        }

        AssertEqual(2400, def.GovernorClamp.ModerateCpuCaps.ProcFreqMaxMHz);
        AssertEqual(3000, def.GovernorClamp.ModerateCpuCaps.ProcFreqMax1MHz);
        AssertEqual(true, def.GovernorClamp.ModerateCpuCapsProvisional);
        AssertEqual(1800, def.GovernorClamp.ModerateGpuMaxMHz);
        AssertEqual(2000, def.GovernorClamp.HardCpuCaps.ProcFreqMaxMHz);
        AssertEqual(2400, def.GovernorClamp.HardCpuCaps.ProcFreqMax1MHz);
        AssertEqual(1500, def.GovernorClamp.HardGpuMaxMHz);

        AssertEqual(87, def.GovernorThresholds.CpuWarnC);
        AssertEqual(95, def.GovernorThresholds.CpuClampC);
        AssertEqual(80, def.GovernorThresholds.CpuStepDownC);
        AssertEqual(80, def.GovernorThresholds.GpuWarnC);
        AssertEqual(85, def.GovernorThresholds.GpuClampC);
        AssertEqual(75, def.GovernorThresholds.GpuStepDownC);
        AssertEqual(true, def.GovernorThresholds.LogOnly);
    }

    private static void AppSettingsV2_MigratesV1FileWithoutDataLossAndMapsLegacyEco()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-v2-mig-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string v1Path = Path.Combine(dir, "v1-settings.json");
            const string v1Json = """
            {
              "BasePlanName": "Gaming (3.6GHz Cap)",
              "AcProfile": {
                "ProcFreqMaxMHz": 2800,
                "ProcFreqMax1MHz": 3600
              },
              "BatteryProfile": {
                "ProcFreqMaxMHz": 2200,
                "ProcFreqMax1MHz": 2800
              },
              "GovernorClamp": {
                "ProcFreqMaxMHz": 2000,
                "ProcFreqMax1MHz": 2400
              },
              "GpuClampMaxMHz": 1500,
              "AutoReclaimExternalPlan": true
            }
            """;
            File.WriteAllText(v1Path, v1Json, new System.Text.UTF8Encoding(false));
            DateTime writeBefore = File.GetLastWriteTimeUtc(v1Path);

            AppSettingsV2 migrated = AppSettingsStore.LoadV2(v1Path);
            AssertEqual(2, migrated.SchemaVersion);
            AssertEqual(PowerProfileId.Performance, migrated.SelectedPowerProfile);
            AssertEqual("Gaming (3.6GHz Cap)", migrated.BasePlanName);
            AssertEqual(true, migrated.AutoReclaimExternalPlan);
            AssertEqual(2800, migrated.GetProfile(PowerProfileId.Performance).AcCpuCaps.ProcFreqMaxMHz);
            AssertEqual(3600, migrated.GetProfile(PowerProfileId.Performance).AcCpuCaps.ProcFreqMax1MHz);
            AssertEqual(2200, migrated.GetProfile(PowerProfileId.Performance).BatteryCpuCaps.ProcFreqMaxMHz);
            AssertEqual(2800, migrated.GetProfile(PowerProfileId.Performance).BatteryCpuCaps.ProcFreqMax1MHz);
            AssertEqual(2000, migrated.GovernorClamp.HardCpuCaps.ProcFreqMaxMHz);
            AssertEqual(2400, migrated.GovernorClamp.HardCpuCaps.ProcFreqMax1MHz);
            AssertEqual(1500, migrated.GovernorClamp.HardGpuMaxMHz);
            AssertEqual(1800, migrated.GovernorClamp.ModerateGpuMaxMHz);
            AssertEqual(v1Json, File.ReadAllText(v1Path), "LoadV2 must not modify v1 file on disk");
            AssertEqual(writeBefore, File.GetLastWriteTimeUtc(v1Path));

            string ecoPath = Path.Combine(dir, "v2-eco.json");
            File.WriteAllText(ecoPath, """
            {
              "SchemaVersion": 2,
              "SelectedPowerProfile": "Eco",
              "PowerProfiles": {
                "Eco": {
                  "Id": "Eco",
                  "DisplayName": "Eco",
                  "AcCpuCaps": { "ProcFreqMaxMHz": 1900, "ProcFreqMax1MHz": 2300 },
                  "BatteryCpuCaps": { "ProcFreqMaxMHz": 1700, "ProcFreqMax1MHz": 2100 },
                  "GpuMaxClockMHz": 1500
                }
              }
            }
            """, new System.Text.UTF8Encoding(false));

            AppSettingsV2 fromEco = AppSettingsStore.LoadV2(ecoPath);
            AssertEqual(PowerProfileId.Efficiency, fromEco.SelectedPowerProfile);
            AssertEqual("Efficiency", fromEco.GetProfile(PowerProfileId.Efficiency).DisplayName);
            AssertEqual(1900, fromEco.GetProfile(PowerProfileId.Efficiency).AcCpuCaps.ProcFreqMaxMHz);
            AssertEqual(2300, fromEco.GetProfile(PowerProfileId.Efficiency).AcCpuCaps.ProcFreqMax1MHz);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsV2_SaveLoadRoundtripSanitizesFloorsTierOrderingAndNoArmedPersist()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-v2-rt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "heimdall-settings.json");
            AppSettingsV2 input = AppSettingsV2.CreateDefault() with
            {
                FixedFanDuty = 999,
                GovernorClamp = new GraduatedClampSettings
                {
                    HardCpuCaps = new CpuFreqCapProfile(400, 500),
                    ModerateCpuCaps = new CpuFreqCapProfile(1100, 1500),
                    HardGpuMaxMHz = 1950,
                    ModerateGpuMaxMHz = 1700
                },
                GovernorThresholds = new GovernorConfig { LogOnly = false },
                ThermalGuard = new ThermalGuardSettings { CpuCutoffC = 88, CpuWarnC = 95, GpuCutoffC = 82, GpuWarnC = 82, GpuHotspotCutoffC = 140 }
            };

            AppSettingsStore.SaveV2(input, path);
            AssertTrue(File.Exists(path + ".bak"), "SaveV2 must write a .bak backup file");

            byte[] raw = File.ReadAllBytes(path);
            AssertTrue(!(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF), "Unexpected UTF-8 BOM");
            string json = System.Text.Encoding.UTF8.GetString(raw);
            AssertTrue(!json.Contains("GovernorActionsArmed", StringComparison.OrdinalIgnoreCase), "GovernorActionsArmed must never be persisted to JSON");

            AppSettingsV2 loaded = AppSettingsStore.LoadV2(path);
            AssertEqual(AppSettingsV2.MaxFixedFanDuty, loaded.FixedFanDuty);
            AssertEqual(WindowsPowerController.MinGovernorClampEcoreMHz, loaded.GovernorClamp.HardCpuCaps.ProcFreqMaxMHz);
            AssertEqual(WindowsPowerController.MinGovernorClampPcoreMHz, loaded.GovernorClamp.HardCpuCaps.ProcFreqMax1MHz);
            AssertTrue(loaded.GovernorClamp.ModerateCpuCaps.ProcFreqMaxMHz >= loaded.GovernorClamp.HardCpuCaps.ProcFreqMaxMHz, "Moderate E cap must be >= Hard E cap");
            AssertTrue(loaded.GovernorClamp.ModerateCpuCaps.ProcFreqMax1MHz >= loaded.GovernorClamp.HardCpuCaps.ProcFreqMax1MHz, "Moderate P cap must be >= Hard P cap");
            AssertEqual(1950, loaded.GovernorClamp.HardGpuMaxMHz);
            AssertTrue(loaded.GovernorClamp.ModerateGpuMaxMHz >= loaded.GovernorClamp.HardGpuMaxMHz, "Moderate GPU cap must be >= Hard GPU cap");
            AssertEqual(true, loaded.GovernorThresholds.LogOnly);
            AssertEqual(false, loaded.GovernorActionsArmed);
            AssertEqual(87, loaded.ThermalGuard.CpuWarnC);
            AssertEqual(81, loaded.ThermalGuard.GpuWarnC);
            AssertEqual<int?>(115, loaded.ThermalGuard.GpuHotspotCutoffC);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsV2_CorruptPrimaryFallsBackToBakAndPreservesCorruptCopy()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-v2-corrupt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            // Case A: valid .bak + corrupt primary -> restores from .bak
            string pathA = Path.Combine(dir, "caseA.json");
            AppSettingsStore.SaveV2(AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Balanced, FixedFanDuty = 195 }, pathA);
            File.WriteAllText(pathA, "{ corrupt json !!!", new System.Text.UTF8Encoding(false));

            AppSettingsV2 recovered = AppSettingsStore.LoadV2(pathA);
            AssertEqual(PowerProfileId.Balanced, recovered.SelectedPowerProfile);
            AssertEqual(195, recovered.FixedFanDuty);

            // Case B: corrupt primary + no .bak -> preserves .corrupt-*.json and returns defaults
            string pathB = Path.Combine(dir, "caseB.json");
            File.WriteAllText(pathB, "{ totally broken", new System.Text.UTF8Encoding(false));

            AppSettingsV2 fallback = AppSettingsStore.LoadV2(pathB);
            AssertEqual(PowerProfileId.Performance, fallback.SelectedPowerProfile);
            string[] corruptCopies = Directory.GetFiles(dir, "caseB.corrupt-*.json");
            AssertEqual(1, corruptCopies.Length, "Expected one preserved .corrupt-*.json copy");
            AssertEqual("{ totally broken", File.ReadAllText(corruptCopies[0]));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsStore_LegacySaveMergesWithoutWipingV2Fields()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-v2-merge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "heimdall-settings.json");
            AppSettingsV2 rich = AppSettingsV2.CreateDefault() with
            {
                SelectedPowerProfile = PowerProfileId.Cool,
                SelectedFanProfile = FanProfileMode.Step,
                FixedFanDuty = 205,
                PerformanceDisableDynamicBoost = true,
                GovernorClamp = new GraduatedClampSettings
                {
                    ModerateCpuCaps = new CpuFreqCapProfile(2450, 3050),
                    ModerateGpuMaxMHz = 1850,
                    HardCpuCaps = new CpuFreqCapProfile(2000, 2400),
                    HardGpuMaxMHz = 1500
                },
                Stage7 = new Stage7BootRecoverySettings
                {
                    ManagedPlanGuid = "abc-123",
                    AutostartDecisionPending = false
                }
            };
            AppSettingsStore.SaveV2(rich, path);

            AppSettingsStore.Save(new CpuCapConfig
            {
                BasePlanName = "Custom Base",
                AcProfile = new CpuFreqCapProfile(2300, 2900),
                BatteryProfile = new CpuFreqCapProfile(1900, 2300),
                GovernorClamp = new CpuFreqCapProfile(1950, 2350),
                GpuClampMaxMHz = 1450,
                AutoReclaimExternalPlan = true
            }, path);

            AppSettingsV2 reloaded = AppSettingsStore.LoadV2(path);
            AssertEqual(PowerProfileId.Cool, reloaded.SelectedPowerProfile);
            AssertEqual(FanProfileMode.Step, reloaded.SelectedFanProfile);
            AssertEqual(205, reloaded.FixedFanDuty);
            AssertEqual(true, reloaded.PerformanceDisableDynamicBoost);
            AssertEqual(1850, reloaded.GovernorClamp.ModerateGpuMaxMHz);
            AssertEqual("abc-123", reloaded.Stage7.ManagedPlanGuid);
            AssertEqual(false, reloaded.Stage7.AutostartDecisionPending);

            AssertEqual("Custom Base", reloaded.BasePlanName);
            AssertEqual(true, reloaded.AutoReclaimExternalPlan);
            AssertEqual(2300, reloaded.GetProfile(PowerProfileId.Cool).AcCpuCaps.ProcFreqMaxMHz);
            AssertEqual(2900, reloaded.GetProfile(PowerProfileId.Cool).AcCpuCaps.ProcFreqMax1MHz);
            AssertEqual(1900, reloaded.GetProfile(PowerProfileId.Cool).BatteryCpuCaps.ProcFreqMaxMHz);
            AssertEqual(2300, reloaded.GetProfile(PowerProfileId.Cool).BatteryCpuCaps.ProcFreqMax1MHz);
            AssertEqual(1950, reloaded.GovernorClamp.HardCpuCaps.ProcFreqMaxMHz);
            AssertEqual(2350, reloaded.GovernorClamp.HardCpuCaps.ProcFreqMax1MHz);
            AssertEqual(1450, reloaded.GovernorClamp.HardGpuMaxMHz);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void ThermalGuard_ReplayThermalGuard_VerifiesMultiSourceAndPhaseDCsv()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-guard-replay-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string csvPath = Path.Combine(dir, "synthetic.csv");
            File.WriteAllText(csvPath, """
                timestamp_local,cpu_temp_c,gpu_temp_ec_c,gpu_temp_nvml_c,gpu_power_w,hwinfo_cpu_pkg_c,hwinfo_core_max_c,hwinfo_gpu_hotspot_c
                2026-12-19 01:00:00.000,83,70,69,60.0,88.5,84.0,78.0
                2026-12-19 01:00:01.000,83,70,69,60.0,88.5,84.0,78.0
                """);
            ThermalGuardReplayReport pkgReplay = SessionAnalyzer.ReplayThermalGuard(csvPath);
            AssertEqual(2, pkgReplay.RowCount);
            AssertEqual(1, pkgReplay.CutoffRowCount);
            AssertTrue(pkgReplay.FirstCutoffMessage?.Contains("CPU 88°C >= 88°C") == true, $"Expected CPU 88C cutoff, got {pkgReplay.FirstCutoffMessage}");

            string gpuCsvPath = Path.Combine(dir, "synthetic-gpu.csv");
            File.WriteAllText(gpuCsvPath, """
                timestamp_local,cpu_temp_c,gpu_temp_ec_c,gpu_temp_nvml_c,gpu_power_w,hwinfo_cpu_pkg_c,hwinfo_core_max_c,hwinfo_gpu_hotspot_c
                2026-12-19 01:00:00.000,79,82,76,85.0,78.0,74.0,83.8
                2026-12-19 01:00:01.000,79,82,79,85.0,78.0,74.0,83.8
                """);
            ThermalGuardReplayReport gpuReplay = SessionAnalyzer.ReplayThermalGuard(gpuCsvPath);
            AssertEqual(1, gpuReplay.CutoffRowCount);
            AssertTrue(gpuReplay.FirstCutoffMessage?.Contains("GPU 82°C >= 82°C") == true, $"Expected GPU 82C cutoff, got {gpuReplay.FirstCutoffMessage}");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        string? phaseDPath = FindRepoFile(Path.Combine("src", "Heimdall.App", "bin", "Release", "net8.0-windows", "logs", "telemetry-20261217-205124.csv"));
        if (phaseDPath != null)
        {
            ThermalGuardReplayReport p0 = SessionAnalyzer.ReplayThermalGuard(
                phaseDPath,
                windowStartLocal: new DateTime(2026, 12, 17, 20, 51, 30),
                windowEndLocal: new DateTime(2026, 12, 17, 20, 55, 56));
            AssertEqual(0, p0.CutoffRowCount, "P0_AUTO_FANS must have 0 cutoffs");
            AssertEqual<int?>(80, p0.PeakGpuC, "P0_AUTO_FANS GPU peak must be 80C");
            AssertEqual<int?>(79, p0.PeakCpuC, "P0_AUTO_FANS CPU peak must be 79C");

            ThermalGuardReplayReport full = SessionAnalyzer.ReplayThermalGuard(phaseDPath);
            AssertEqual(2015, full.RowCount);
            AssertTrue(full.FirstCutoffLocal.HasValue, "Full Phase D replay must hit cutoff");
            var expectedFirstCut = new DateTime(2026, 12, 17, 21, 2, 58, 712);
            AssertTrue(Math.Abs((full.FirstCutoffLocal!.Value - expectedFirstCut).TotalMilliseconds) <= 1.0,
                $"Expected first cutoff at {expectedFirstCut:HH:mm:ss.fff}, got {full.FirstCutoffLocal:HH:mm:ss.fff}");
            AssertTrue(full.FirstCutoffMessage?.Contains("GPU 82°C >= 82°C") == true,
                $"Expected GPU 82C cutoff message, got {full.FirstCutoffMessage}");
        }
    }

    private static void ProfileSafetyFloor_StaticMatrixBlocksQuietOnPerfBalancedAndEnforcesDataDerivedFloors()
    {
        foreach (StaticFanFloorRule rule in ProfileSafetyFloor.GetAllRules())
        {
            AssertTrue(!string.IsNullOrWhiteSpace(rule.QuietPolicyRationale), $"{rule.Profile} missing QuietPolicyRationale");
            AssertTrue(!string.IsNullOrWhiteSpace(rule.FixedFloorRationale), $"{rule.Profile} missing FixedFloorRationale");
            AssertTrue(!string.IsNullOrWhiteSpace(rule.AnchorMeasurement), $"{rule.Profile} missing AnchorMeasurement");
        }

        // Performance: Quiet blocked -> Normal; Fixed floor 160
        FanSafetyResolution pQuiet = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Quiet, 180);
        AssertEqual(FanProfileMode.Normal, pQuiet.EffectiveMode);
        AssertEqual(true, pQuiet.StaticFloorApplied);
        FanSafetyResolution pLow = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Fixed, 100);
        AssertEqual(160, pLow.EffectiveFixedDuty);
        AssertEqual(true, pLow.StaticFloorApplied);
        FanSafetyResolution pOk = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Fixed, 160);
        AssertEqual(160, pOk.EffectiveFixedDuty);
        AssertEqual(false, pOk.StaticFloorApplied);
        foreach (FanProfileMode m in new[] { FanProfileMode.Normal, FanProfileMode.Auto, FanProfileMode.Step })
            AssertEqual(false, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, m, 180).StaticFloorApplied);

        // Balanced: Quiet blocked -> Normal; Fixed floor 141
        FanSafetyResolution bQuiet = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Balanced, FanProfileMode.Quiet, 180);
        AssertEqual(FanProfileMode.Normal, bQuiet.EffectiveMode);
        AssertEqual(true, bQuiet.StaticFloorApplied);
        FanSafetyResolution bLow = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Balanced, FanProfileMode.Fixed, 120);
        AssertEqual(141, bLow.EffectiveFixedDuty);
        AssertEqual(true, bLow.StaticFloorApplied);
        FanSafetyResolution bOk = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Balanced, FanProfileMode.Fixed, 141);
        AssertEqual(141, bOk.EffectiveFixedDuty);
        AssertEqual(false, bOk.StaticFloorApplied);

        // Cool: Quiet allowed (dynamic floor backstop); Fixed floor 103
        FanSafetyResolution cQuiet = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Cool, FanProfileMode.Quiet, 180);
        AssertEqual(FanProfileMode.Quiet, cQuiet.EffectiveMode);
        AssertEqual(false, cQuiet.StaticFloorApplied);
        FanSafetyResolution cLow = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Cool, FanProfileMode.Fixed, 80);
        AssertEqual(103, cLow.EffectiveFixedDuty);
        AssertEqual(true, cLow.StaticFloorApplied);
        FanSafetyResolution cOk = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Cool, FanProfileMode.Fixed, 103);
        AssertEqual(103, cOk.EffectiveFixedDuty);
        AssertEqual(false, cOk.StaticFloorApplied);

        // Efficiency: Quiet allowed (dynamic floor backstop); Fixed floor 89
        FanSafetyResolution eQuiet = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Quiet, 180);
        AssertEqual(FanProfileMode.Quiet, eQuiet.EffectiveMode);
        AssertEqual(false, eQuiet.StaticFloorApplied);
        FanSafetyResolution eLow = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Fixed, 70);
        AssertEqual(89, eLow.EffectiveFixedDuty);
        AssertEqual(true, eLow.StaticFloorApplied);
        FanSafetyResolution eOk = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Fixed, 89);
        AssertEqual(89, eOk.EffectiveFixedDuty);
        AssertEqual(false, eOk.StaticFloorApplied);
    }

    private static void ProfileSafetyFloor_DynamicThermalFloorFiltersSpikesEngagesAt5sAndReleasesWith30sHysteresis()
    {
        var tracker = new DynamicThermalFloorTracker();
        var t0 = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

        // Single-tick 85C GPU spike must be rejected by 3-point median filter
        int[] spikeSeq = [55, 55, 85, 55, 55, 55, 55, 55];
        for (int s = 0; s < spikeSeq.Length; s++)
        {
            FanSafetyResolution r = tracker.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 58, GpuTempC = spikeSeq[s] },
                new GpuTelemetry { IsAvailable = true, TempC = spikeSeq[s] },
                null,
                PowerProfileId.Efficiency,
                FanProfileMode.Quiet,
                89);
            AssertEqual(false, r.DynamicFloorApplied, $"Spike leaked at s={s}");
            AssertEqual(FanProfileMode.Quiet, r.EffectiveMode);
        }

        // Sustained 73C GPU (>= 72C engage): fill filter window + hold 4s (not engaged), 5s (engaged)
        tracker.Reset();
        for (int s = 0; s < 5; s++)
        {
            FanSafetyResolution r = tracker.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 73 },
                new GpuTelemetry { IsAvailable = true, TempC = 73 },
                null,
                PowerProfileId.Efficiency,
                FanProfileMode.Quiet,
                89);
            AssertEqual(false, r.DynamicFloorActive, $"Should not engage before 5s hold (s={s})");
        }

        FanSafetyResolution engagedQuiet = tracker.Evaluate(
            t0.AddSeconds(5),
            new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 73 },
            new GpuTelemetry { IsAvailable = true, TempC = 73 },
            null,
            PowerProfileId.Efficiency,
            FanProfileMode.Quiet,
            89);
        AssertEqual(true, engagedQuiet.DynamicFloorActive);
        AssertEqual(true, engagedQuiet.DynamicFloorApplied);
        AssertEqual(FanProfileMode.Normal, engagedQuiet.EffectiveMode);

        FanSafetyResolution engagedFixedLow = tracker.Evaluate(
            t0.AddSeconds(6),
            new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 73 },
            new GpuTelemetry { IsAvailable = true, TempC = 73 },
            null,
            PowerProfileId.Efficiency,
            FanProfileMode.Fixed,
            89);
        AssertEqual(true, engagedFixedLow.DynamicFloorApplied);
        AssertEqual(160, engagedFixedLow.EffectiveFixedDuty);

        FanSafetyResolution engagedFixedHigh = tracker.Evaluate(
            t0.AddSeconds(7),
            new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 73 },
            new GpuTelemetry { IsAvailable = true, TempC = 73 },
            null,
            PowerProfileId.Cool,
            FanProfileMode.Fixed,
            180);
        AssertEqual(true, engagedFixedHigh.DynamicFloorActive);
        AssertEqual(false, engagedFixedHigh.DynamicFloorApplied);
        AssertEqual(180, engagedFixedHigh.EffectiveFixedDuty);

        // Hysteresis band (68C GPU, between 65C release and 72C engage): must stay active even after 40s
        for (int s = 8; s <= 48; s++)
        {
            FanSafetyResolution r = tracker.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 68 },
                new GpuTelemetry { IsAvailable = true, TempC = 68 },
                null,
                PowerProfileId.Efficiency,
                FanProfileMode.Quiet,
                89);
            AssertEqual(true, r.DynamicFloorActive, $"Must stay active inside hysteresis band at s={s}");
        }

        // Cool below 70/65 (CPU 68, GPU 64): filter settles in 2 ticks -> holds 29s -> releases at 30s
        int releaseTick = -1;
        for (int s = 49; s <= 90; s++)
        {
            FanSafetyResolution r = tracker.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 68, GpuTempC = 64 },
                new GpuTelemetry { IsAvailable = true, TempC = 64 },
                null,
                PowerProfileId.Efficiency,
                FanProfileMode.Quiet,
                89);
            if (!r.DynamicFloorActive)
            {
                releaseTick = s;
                AssertEqual(FanProfileMode.Quiet, r.EffectiveMode);
                break;
            }
        }
        AssertTrue(releaseTick >= 79 && releaseTick <= 82, $"Expected release ~30s after cooling filter settles, got s={releaseTick}");

        // HWiNFO CPU Package >= 78C also triggers engage even when EC CPU is 70C
        tracker.Reset();
        bool hwEngaged = false;
        for (int s = 0; s <= 6; s++)
        {
            FanSafetyResolution r = tracker.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 70, GpuTempC = 55 },
                new GpuTelemetry { IsAvailable = true, TempC = 55 },
                new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 79.0 },
                PowerProfileId.Cool,
                FanProfileMode.Quiet,
                103);
            if (r.DynamicFloorActive)
            {
                hwEngaged = true;
                AssertEqual(FanProfileMode.Normal, r.EffectiveMode);
                break;
            }
        }
        AssertTrue(hwEngaged, "HWiNFO CPU Package >= 78C must engage Dynamic Thermal Floor");
    }

    private static void ProfileClampCalculator_MinProfileClampAcrossProfilesAndAcBatteryMidClamp()
    {
        Dictionary<PowerProfileId, PowerProfileSpec> profiles = ProfileCatalog.CreateDefaultPowerProfiles();
        var clamp = new GraduatedClampSettings(); // Mod 2400/3000 + GPU 1800; Hard 2000/2400 + GPU 1500

        // Performance AC -> Battery -> AC mid-Moderate
        PowerProfileSpec perf = profiles[PowerProfileId.Performance];
        AssertEqual(new CpuFreqCapProfile(2800, 3600), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, true, GovernorClampTier.None, clamp));
        AssertEqual<int?>(null, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(perf, GovernorClampTier.None, clamp));
        AssertEqual(new CpuFreqCapProfile(2400, 3000), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, true, GovernorClampTier.Moderate, clamp));
        AssertEqual(new CpuFreqCapProfile(2200, 2800), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, false, GovernorClampTier.Moderate, clamp)); // stricter battery wins
        AssertEqual(new CpuFreqCapProfile(2400, 3000), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, true, GovernorClampTier.Moderate, clamp));
        AssertEqual<int?>(1800, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(perf, GovernorClampTier.Moderate, clamp));

        // Performance AC -> Battery -> AC mid-Hard
        AssertEqual(new CpuFreqCapProfile(2000, 2400), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, true, GovernorClampTier.Hard, clamp));
        AssertEqual(new CpuFreqCapProfile(2000, 2400), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, false, GovernorClampTier.Hard, clamp));
        AssertEqual(new CpuFreqCapProfile(2000, 2400), ProfileClampCalculator.ComputeEffectiveCpuCaps(perf, true, GovernorClampTier.Hard, clamp));
        AssertEqual<int?>(1500, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(perf, GovernorClampTier.Hard, clamp));

        // Balanced
        PowerProfileSpec bal = profiles[PowerProfileId.Balanced];
        AssertEqual<int?>(2100, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(bal, GovernorClampTier.None, clamp));
        AssertEqual<int?>(1800, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(bal, GovernorClampTier.Moderate, clamp));
        AssertEqual<int?>(1500, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(bal, GovernorClampTier.Hard, clamp));

        // Cool
        PowerProfileSpec cool = profiles[PowerProfileId.Cool];
        AssertEqual(new CpuFreqCapProfile(2400, 3000), ProfileClampCalculator.ComputeEffectiveCpuCaps(cool, true, GovernorClampTier.Moderate, clamp));
        AssertEqual(new CpuFreqCapProfile(2000, 2400), ProfileClampCalculator.ComputeEffectiveCpuCaps(cool, false, GovernorClampTier.Moderate, clamp));
        AssertEqual<int?>(1800, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(cool, GovernorClampTier.Moderate, clamp));
        AssertEqual<int?>(1500, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(cool, GovernorClampTier.Hard, clamp));

        // Efficiency: Moderate clamp must never loosen stricter profile or battery caps
        PowerProfileSpec eff = profiles[PowerProfileId.Efficiency];
        AssertEqual(new CpuFreqCapProfile(2000, 2400), ProfileClampCalculator.ComputeEffectiveCpuCaps(eff, true, GovernorClampTier.Moderate, clamp));
        AssertEqual(new CpuFreqCapProfile(1800, 2200), ProfileClampCalculator.ComputeEffectiveCpuCaps(eff, false, GovernorClampTier.Moderate, clamp));
        AssertEqual<int?>(1500, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(eff, GovernorClampTier.Moderate, clamp));
        AssertEqual(new CpuFreqCapProfile(1800, 2200), ProfileClampCalculator.ComputeEffectiveCpuCaps(eff, false, GovernorClampTier.Hard, clamp));
        AssertEqual<int?>(1500, ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(eff, GovernorClampTier.Hard, clamp));

        // Unlimited profile cap (0/0) still gets clamped
        PowerProfileSpec unlimited = perf with { AcCpuCaps = new CpuFreqCapProfile(0, 0) };
        AssertEqual(new CpuFreqCapProfile(2400, 3000), ProfileClampCalculator.ComputeEffectiveCpuCaps(unlimited, true, GovernorClampTier.Moderate, clamp));
        AssertEqual(new CpuFreqCapProfile(2000, 2400), ProfileClampCalculator.ComputeEffectiveCpuCaps(unlimited, true, GovernorClampTier.Hard, clamp));

        // DynamicBoostOff toggle allowed ONLY on Performance
        AssertEqual(true, ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(perf, true));
        AssertEqual(false, ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(perf, false));
        AssertEqual(false, ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(bal, true));
        AssertEqual(false, ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(cool, true));
        AssertEqual(false, ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(eff, true));
    }

    private static void Governor_TwoTierGraduatedClamp_EscalatesStepsDownAndHandlesSevereOvershoot()
    {
        var t0 = new DateTime(2026, 12, 20, 14, 0, 0, DateTimeKind.Utc);

        // Path A: Warning -> Clamp(Moderate) -> Clamp(Hard) -> Clamp(Moderate) -> Warning -> Normal
        var govA = new TemperatureGovernor();
        int s = 0;
        GovernorEvaluation? sawWarn = null, sawMod = null, sawHard = null;
        for (; s <= 40; s++)
        {
            // Gradual +0.3C/s rise 85 -> 95C on CPU (<= 95C threshold throughout, tests slope-based escalation)
            int cpu = Math.Min(95, 85 + (int)Math.Floor(s * 0.3));
            GovernorEvaluation ev = EvalAt(govA, t0, s, cpu, 62, 50.0);
            if (sawWarn == null && ev.State == GovernorState.Warning) sawWarn = ev;
            if (sawMod == null && ev.State == GovernorState.Clamp && ev.ClampTier == GovernorClampTier.Moderate) sawMod = ev;
            if (sawHard == null && ev.State == GovernorState.Clamp && ev.ClampTier == GovernorClampTier.Hard)
            {
                sawHard = ev;
                break;
            }
        }
        AssertTrue(sawWarn != null, "Expected Warning");
        AssertTrue(sawMod != null && sawMod.IntendedAction == GovernorAction.WouldClampPower, "Expected Moderate Clamp");
        AssertTrue(sawHard != null && sawHard.IntendedAction == GovernorAction.WouldEscalateToHardClamp, "Expected Hard Clamp escalation");
        AssertEqual("Clamp(Hard)", sawHard!.StateDisplayName);

        // Cool below 80/75 continuously -> Hard -> Moderate -> Warning -> Normal (each ~30s)
        GovernorEvaluation? stepToMod = null, stepToWarn = null, stepToNorm = null;
        for (int k = 1; k <= 120; k++)
        {
            GovernorEvaluation ev = EvalAt(govA, t0, s + k, 64 + (k % 2), 59 + (k % 2), 15.0);
            if (stepToMod == null && ev.IntendedAction == GovernorAction.WouldStepDownToModerate) stepToMod = ev;
            if (stepToWarn == null && ev.IntendedAction == GovernorAction.WouldStepDownToWarning) stepToWarn = ev;
            if (stepToNorm == null && ev.IntendedAction == GovernorAction.WouldReleaseToNormal)
            {
                stepToNorm = ev;
                break;
            }
        }
        AssertTrue(stepToMod != null && stepToMod.ClampTier == GovernorClampTier.Moderate, "Expected Hard -> Moderate step-down");
        AssertTrue(stepToWarn != null && stepToWarn.State == GovernorState.Warning && stepToWarn.ClampTier == GovernorClampTier.None, "Expected Moderate -> Warning step-down");
        AssertTrue(stepToNorm != null && stepToNorm.State == GovernorState.Normal, "Expected Warning -> Normal release");

        // Path B: GPU > 85C (86C) enters Moderate, stays above 85C for 10s -> escalates to Hard
        var govB = new TemperatureGovernor();
        EvalAt(govB, t0, 0, 70, 80, 70.0);
        EvalAt(govB, t0, 1, 70, 86, 70.0);
        GovernorEvaluation modB = EvalAt(govB, t0, 2, 70, 86, 70.0);
        AssertEqual(GovernorState.Clamp, modB.State);
        AssertEqual(GovernorClampTier.Moderate, modB.ClampTier);
        GovernorEvaluation hardB = modB;
        for (int i = 3; i <= 14; i++)
        {
            hardB = EvalAt(govB, t0, i, 70, 86, 70.0);
            if (hardB.ClampTier == GovernorClampTier.Hard) break;
        }
        AssertEqual(GovernorClampTier.Hard, hardB.ClampTier);
        AssertEqual(GovernorAction.WouldEscalateToHardClamp, hardB.IntendedAction);

        // Path C: Severe overshoot (CPU >= 98C or GPU >= 88C) jumps straight to Hard
        var govC = new TemperatureGovernor();
        EvalAt(govC, t0, 0, 72, 62, 50.0);
        EvalAt(govC, t0, 1, 99, 62, 50.0);
        GovernorEvaluation sevCpu = EvalAt(govC, t0, 2, 99, 62, 50.0);
        AssertEqual(GovernorState.Clamp, sevCpu.State);
        AssertEqual(GovernorClampTier.Hard, sevCpu.ClampTier);
        AssertEqual(GovernorAction.WouldEscalateToHardClamp, sevCpu.IntendedAction);

        var govC2 = new TemperatureGovernor();
        EvalAt(govC2, t0, 0, 72, 70, 60.0);
        EvalAt(govC2, t0, 1, 72, 89, 60.0);
        GovernorEvaluation sevGpu = EvalAt(govC2, t0, 2, 72, 89, 60.0);
        AssertEqual(GovernorClampTier.Hard, sevGpu.ClampTier);
        AssertEqual(GovernorAction.WouldEscalateToHardClamp, sevGpu.IntendedAction);

        // Path D: SensorFault in Clamp(Hard) resets ClampTier to None
        var govD = new TemperatureGovernor();
        EvalAt(govD, t0, 0, 72, 62, 50.0);
        EvalAt(govD, t0, 1, 99, 62, 50.0);
        EvalAt(govD, t0, 2, 99, 62, 50.0);
        AssertEqual(GovernorClampTier.Hard, govD.ClampTier);
        EvalAt(govD, t0, 3, null, 62, 50.0);
        GovernorEvaluation faultEv = EvalAt(govD, t0, 9, null, 62, 50.0);
        AssertEqual(GovernorState.SensorFault, faultEv.State);
        AssertEqual(GovernorClampTier.None, faultEv.ClampTier);
    }

    private static void Governor_TwoTierReplay_ZeroFalseClampsAcrossAllRealAndDec10Csvs()
    {
        string[] realCsvs =
        [
            Path.Combine("src", "Heimdall.App", "bin", "Release", "net8.0-windows", "logs", "telemetry-20261214-014246.csv"),
            Path.Combine("src", "Heimdall.App", "bin", "Release", "net8.0-windows", "logs", "telemetry-20261215-012456.csv"),
            Path.Combine("src", "Heimdall.App", "bin", "Release", "net8.0-windows", "logs", "telemetry-20261217-205124.csv")
        ];

        foreach (string rel in realCsvs)
        {
            string? full = FindRepoFile(rel);
            if (full == null) continue;

            foreach (bool noHw in new[] { false, true })
            {
                SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(full, replayGovernor: true, ignoreHwinfo: noHw);
                AssertEqual(0, rep.WouldModerateClampCount, $"{Path.GetFileName(full)} (ignoreHwinfo={noHw}) had Moderate clamp");
                AssertEqual(0, rep.WouldHardClampCount, $"{Path.GetFileName(full)} (ignoreHwinfo={noHw}) had Hard clamp");
                AssertEqual(0, rep.WouldClampCount, $"{Path.GetFileName(full)} (ignoreHwinfo={noHw}) had total clamp");
                AssertEqual(0, rep.SensorFaultCount, $"{Path.GetFileName(full)} (ignoreHwinfo={noHw}) had SensorFault");
            }
        }

        foreach (string legacy in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "eco-mine.csv"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "gcc-eco.csv")
                 })
        {
            if (!File.Exists(legacy)) continue;
            LegacyReplayReport lr = SessionAnalyzer.ReplayLegacyGpuCsv(legacy);
            AssertTrue(!lr.Transitions.Any(t => t.Transition.Contains("Clamp", StringComparison.OrdinalIgnoreCase)),
                $"{Path.GetFileName(legacy)} unexpectedly entered Clamp");
        }
    }

    private sealed class FakeReconcilerAdapter : IReconcilerHardwareAdapter
    {
        public readonly List<string> CallOrder = [];
        public readonly List<int> SetFixedFanDuties = [];
        public int ReleaseFixedFanCount;
        public readonly List<(bool OnAc, CpuFreqCapProfile Caps)> AppliedCaps = [];
        public readonly List<(CpuFreqCapProfile Ac, CpuFreqCapProfile Dc)> RestoredBothCaps = [];
        public readonly List<(int Min, int Max)> LockedGpu = [];
        public int ResetGpuCount;
        public readonly List<bool> DynamicBoostOffCalls = [];
        public readonly List<byte> RestoredDynamicBoostBaselines = [];
        public readonly List<bool> AutoFanCalls = [];
        public readonly List<byte> RestoredAutoFanBaselines = [];
        public readonly List<bool> StepFanCalls = [];
        public readonly List<byte> RestoredStepFanBaselines = [];
        public readonly List<byte> NvTgtCalls = [];
        public readonly List<byte> RestoredNvTgtBaselines = [];
        public readonly List<WatchdogOwnershipSnapshot> WatchdogSyncs = [];
        public int ReclonePlanCount;
        public int RestorePlanCount;
        public readonly List<int?> ChargeLimitCalls = [];
        public bool SimulateChargeMismatch;

        public Guid ManagedGuid = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public Guid OriginalGuid = Guid.Parse("22222222-2222-2222-2222-222222222222");
        public Guid ActivePlanGuid = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public bool AllowAutoReclaim = true;
        public bool SimulateUnverifiedWrites;
        public bool FailNextGpuLock;
        public int? FailGpuLockMaxMHz;
        public int? FailFixedFanDuty;
        public GpuClockStatus ClockStatusToReturn = new(true, 1800, 1800, 8000, 2535, "P0", 60, 60, 120, 120, false, null);

        public FanWriteResult SetFixedFans(int duty)
        {
            CallOrder.Add($"SetFixedFans({duty})");
            SetFixedFanDuties.Add(duty);
            if (FailFixedFanDuty.HasValue && FailFixedFanDuty.Value == duty)
                return new FanWriteResult(false, false, "set", 1, null, null, null, null, null, $"mock failed fixed {duty}");
            bool verified = !SimulateUnverifiedWrites;
            return new FanWriteResult(true, verified, "set", 1, duty, duty, duty, 6500, 6200, verified ? $"mock fixed {duty}" : $"mock unverified fixed {duty}");
        }

        public FanWriteResult ReleaseFixedFans()
        {
            CallOrder.Add("ReleaseFixedFans");
            ReleaseFixedFanCount++;
            return new FanWriteResult(true, true, "release", 0, 0, 98, 98, 3200, 3000, "mock release fixed");
        }

        public EcFlagWriteResult SetAutoFanStatus(bool enable)
        {
            CallOrder.Add($"SetAutoFanStatus({enable})");
            AutoFanCalls.Add(enable);
            byte v = enable ? (byte)1 : (byte)0;
            return new EcFlagWriteResult(true, true, "SetAutoFanStatus", v, v, $"mock auto={enable}");
        }

        public EcFlagWriteResult RestoreAutoFanToBaseline(byte baseline)
        {
            CallOrder.Add($"RestoreAutoFan({baseline})");
            RestoredAutoFanBaselines.Add(baseline);
            return new EcFlagWriteResult(true, true, "SetAutoFanStatus", baseline, baseline, $"mock restore auto={baseline}");
        }

        public EcFlagWriteResult SetStepFanStatus(bool enable)
        {
            CallOrder.Add($"SetStepFanStatus({enable})");
            StepFanCalls.Add(enable);
            byte v = enable ? (byte)1 : (byte)0;
            return new EcFlagWriteResult(true, true, "SetStepFanStatus", v, v, $"mock step={enable}");
        }

        public EcFlagWriteResult RestoreStepFanToBaseline(byte baseline)
        {
            CallOrder.Add($"RestoreStepFan({baseline})");
            RestoredStepFanBaselines.Add(baseline);
            return new EcFlagWriteResult(true, true, "SetStepFanStatus", baseline, baseline, $"mock restore step={baseline}");
        }

        public EcFlagWriteResult SetNvThermalTarget(byte value)
        {
            CallOrder.Add($"SetNvThermalTarget({value})");
            NvTgtCalls.Add(value);
            return new EcFlagWriteResult(true, true, "SetNvThermalTarget", value, value, $"mock nvtgt={value}");
        }

        public EcFlagWriteResult RestoreNvThermalTargetToBaseline(byte baseline)
        {
            CallOrder.Add($"RestoreNvThermalTarget({baseline})");
            RestoredNvTgtBaselines.Add(baseline);
            return new EcFlagWriteResult(true, true, "SetNvThermalTarget", baseline, baseline, $"mock restore nvtgt={baseline}");
        }

        public EcFlagWriteResult SetDynamicBoostOff(bool disable)
        {
            CallOrder.Add($"SetDynamicBoostOff({disable})");
            DynamicBoostOffCalls.Add(disable);
            byte setter = disable ? (byte)0 : (byte)1;
            int getter = disable ? 1 : 0; // inverted polarity!
            return new EcFlagWriteResult(true, true, "SetDynamicBoostStatus", setter, getter, $"mock dynOff={disable} (get={getter})");
        }

        public EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetterValue)
        {
            CallOrder.Add($"RestoreDynamicBoost({baselineGetterValue})");
            RestoredDynamicBoostBaselines.Add(baselineGetterValue);
            byte setter = baselineGetterValue == 0 ? (byte)1 : (byte)0;
            return new EcFlagWriteResult(true, true, "SetDynamicBoostStatus", setter, baselineGetterValue, $"mock restore dyn getter={baselineGetterValue}");
        }

        public bool GetActivePlan(out Guid guid, out string name)
        {
            guid = ActivePlanGuid;
            name = ActivePlanGuid == ManagedGuid ? WindowsPowerController.ManagedPlanName : "Gaming (3.6GHz Cap)";
            return true;
        }

        public PlanEnsureResult EnsureAndActivateManagedPlan(string basePlanName, string? fallbackOriginalGuid)
        {
            CallOrder.Add($"EnsureAndActivateManagedPlan({basePlanName})");
            if (!AllowAutoReclaim)
                return new PlanEnsureResult(false, Guid.Empty, "ExternalPlan", ManagedGuid, false, "Blocked reclaim");

            ActivePlanGuid = ManagedGuid;
            return new PlanEnsureResult(true, OriginalGuid, "Gaming (3.6GHz Cap)", ManagedGuid, false, "mock ensured");
        }

        public PlanEnsureResult RecloneManagedPlan(string basePlanName, string? fallbackOriginalGuid)
        {
            CallOrder.Add($"RecloneManagedPlan({basePlanName})");
            ReclonePlanCount++;
            ActivePlanGuid = ManagedGuid;
            return new PlanEnsureResult(true, OriginalGuid, basePlanName, ManagedGuid, true, "mock recloned");
        }

        public bool RestoreOriginalPlan(Guid originalPlanGuid, out string message)
        {
            CallOrder.Add($"RestoreOriginalPlan({originalPlanGuid})");
            RestorePlanCount++;
            ActivePlanGuid = originalPlanGuid;
            message = $"mock restored {originalPlanGuid}";
            return true;
        }

        public ChargeWriteResult SetBatteryChargeLimit(int? stopPercent)
        {
            CallOrder.Add($"SetBatteryChargeLimit({stopPercent?.ToString() ?? "FULL"})");
            ChargeLimitCalls.Add(stopPercent);
            byte pol = stopPercent.HasValue ? GigabyteWmiWriter.ChargePolicyCustomStop : GigabyteWmiWriter.ChargePolicyFull;
            byte stop = stopPercent.HasValue ? (byte)stopPercent.Value : GigabyteWmiWriter.FullCapacityStopArg;
            int actualStop = SimulateChargeMismatch ? 80 : stop;
            bool ok = GigabyteWmiWriter.VerifyChargeReadback(pol, stop, pol, actualStop);
            return new ChargeWriteResult(true, ok, pol, stop, pol, actualStop, ok ? $"mock charge verified {stop}%" : $"mock mismatch expected {stop} got {actualStop}");
        }

        public CpuCapApplyResult ApplyFrequencyCaps(Guid planGuid, bool onAc, CpuFreqCapProfile effectiveCaps)
        {
            CallOrder.Add($"ApplyFrequencyCaps({(onAc ? "AC" : "DC")},{effectiveCaps.ProcFreqMaxMHz}/{effectiveCaps.ProcFreqMax1MHz})");
            AppliedCaps.Add((onAc, effectiveCaps));
            return new CpuCapApplyResult(true, true, onAc, effectiveCaps.ProcFreqMaxMHz, effectiveCaps.ProcFreqMax1MHz, effectiveCaps.ProcFreqMaxMHz, effectiveCaps.ProcFreqMax1MHz, planGuid, "mock apply caps");
        }

        public (CpuCapApplyResult Ac, CpuCapApplyResult Dc) ApplyProfileBothSources(Guid planGuid, CpuFreqCapProfile acProfile, CpuFreqCapProfile dcProfile)
        {
            CallOrder.Add($"ApplyProfileBothSources(AC={acProfile.ProcFreqMaxMHz}/{acProfile.ProcFreqMax1MHz},DC={dcProfile.ProcFreqMaxMHz}/{dcProfile.ProcFreqMax1MHz})");
            RestoredBothCaps.Add((acProfile, dcProfile));
            return (
                new CpuCapApplyResult(true, true, true, acProfile.ProcFreqMaxMHz, acProfile.ProcFreqMax1MHz, acProfile.ProcFreqMaxMHz, acProfile.ProcFreqMax1MHz, planGuid, "mock AC"),
                new CpuCapApplyResult(true, true, false, dcProfile.ProcFreqMaxMHz, dcProfile.ProcFreqMax1MHz, dcProfile.ProcFreqMaxMHz, dcProfile.ProcFreqMax1MHz, planGuid, "mock DC"));
        }

        public GpuClockActionResult LockGpuClocks(int minMHz, int maxMHz)
        {
            CallOrder.Add($"LockGpuClocks({minMHz},{maxMHz})");
            LockedGpu.Add((minMHz, maxMHz));
            if (FailNextGpuLock || (FailGpuLockMaxMHz.HasValue && FailGpuLockMaxMHz.Value == maxMHz))
            {
                FailNextGpuLock = false;
                return new GpuClockActionResult(false, false, "lock", minMHz, maxMHz, null, "mock lock failure");
            }
            bool verified = !SimulateUnverifiedWrites;
            return new GpuClockActionResult(true, verified, "lock", minMHz, maxMHz, ClockStatusToReturn, verified ? $"mock locked {maxMHz}" : $"mock unverified locked {maxMHz}");
        }

        public GpuClockActionResult ResetGpuClocks()
        {
            CallOrder.Add("ResetGpuClocks");
            ResetGpuCount++;
            return new GpuClockActionResult(true, true, "reset", null, null, null, "mock reset");
        }

        public GpuClockStatus ReadGpuClockStatus() => ClockStatusToReturn;

        public void SyncWatchdogState(WatchdogOwnershipSnapshot ownership) => WatchdogSyncs.Add(ownership);
    }

    private sealed class FakeWatchdogController : IWatchdogProcessController
    {
        public bool IsAlive { get; set; }
        public int StartCount;
        public int StopCount;
        public readonly List<DateTime> Heartbeats = [];

        public bool Start(string watchdogExePath, int parentPid, string statePath, string heartbeatPath, int timeoutMs, out string? error)
        {
            error = null;
            StartCount++;
            IsAlive = true;
            return true;
        }

        public void StopCleanly()
        {
            StopCount++;
            IsAlive = false;
        }

        public void TouchHeartbeat(string heartbeatPath, DateTime utcNow) => Heartbeats.Add(utcNow);
    }

    private static string UniqueTestMutex() => $@"Local\AorusTest_{Guid.NewGuid():N}";

    private static void SessionAnalyzer_ScanLiveCsvForGuardCutoffs_FindsUnmarkedGapCutoffsAndFlagsSweep()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-cutscan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string csv = Path.Combine(dir, "run.csv");
            File.WriteAllText(csv, """
                timestamp_local,gpu_power_w,gpu_limit_w,gpu_clock_mhz,gpu_util_pct,gpu_temp_ec_c,gpu_temp_nvml_c,hwinfo_gpu_hotspot_c,cpu_temp_c,hwinfo_cpu_pkg_c,cpu_duty_raw,gpu_duty_raw,fan1_rpm,fan2_rpm,guard_state,guard_message
                2026-12-20 10:00:00.000,95.0,100.0,2400,98,66,64,74.0,65,65,229,229,6500,6200,Ok,OK
                2026-12-20 10:00:01.000,12.0,100.0,300,5,82,79,85.0,70,70,141,141,4400,4200,Cutoff,CUTOFF: GPU 82C >= 82C
                """);

            FullCsvGuardCutoffScanResult scan = SessionAnalyzer.ScanLiveCsvForGuardCutoffs(csv);
            AssertEqual(true, scan.HasCutoff);
            AssertEqual(1, scan.CutoffRowCount);
            AssertEqual(2, scan.TotalRows);
            AssertTrue(scan.FirstCutoffMessage?.Contains("GPU 82C >= 82C") == true, $"Unexpected msg: {scan.FirstCutoffMessage}");

            GpuSweepRunSummary run = GpuSweepAnalyzer.AnalyzeRunCsv(GpuSweepAnalyzer.DefaultRuns[0], csv, 130.0, 100.0, 160.0, aborted: false, abortReason: null);
            AssertEqual(true, run.Aborted, "Sweep analyzer must abort when full CSV contains Cutoff even in cooldown row");
            AssertEqual(1, run.GuardCutoffRowCount);
            AssertTrue(run.AbortReason?.Contains("Full-CSV ThermalGuard Cutoff") == true, $"Unexpected abort reason: {run.AbortReason}");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        string? phaseD = FindRepoFile(Path.Combine("src", "Heimdall.App", "bin", "Release", "net8.0-windows", "logs", "telemetry-20261217-205124.csv"));
        if (phaseD != null)
        {
            FullCsvGuardCutoffScanResult realScan = SessionAnalyzer.ScanLiveCsvForGuardCutoffs(phaseD);
            AssertEqual(true, realScan.HasCutoff);
            AssertEqual(743, realScan.CutoffRowCount); // 743 recorded Cutoff rows (user acknowledged later; un-ack'd replay is 1482)
            var expected = new DateTime(2026, 12, 17, 21, 2, 58, 712);
            AssertTrue(realScan.FirstCutoffLocal.HasValue && Math.Abs((realScan.FirstCutoffLocal.Value - expected).TotalMilliseconds) <= 1.0,
                $"Expected Phase D first cutoff at {expected:HH:mm:ss.fff}, got {realScan.FirstCutoffLocal:HH:mm:ss.fff}");

            SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(phaseD, replayGovernor: false);
            AssertEqual(743, rep.RecordedGuardCutoffRowCount);
            AssertTrue(SessionAnalyzer.FormatMarkdownReport(rep).Contains("Recorded ThermalGuard Cutoffs (Full CSV):", StringComparison.Ordinal), "Expected Recorded ThermalGuard Cutoffs line in report");
        }
    }

    private static void GpuClockController_LockPreservesPriorMarkerOnRelockFailureAndDeletesWhenNoPriorLock()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-marker-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string marker = Path.Combine(dir, "gpu-clock-lock.marker");
            var statusOk = new GpuClockStatus(true, 1800, 1800, 8000, 2535, "P0", 60, 60, 120, 120, false, null);

            // First lock fails -> no prior marker -> marker deleted
            GpuClockActionResult r1 = GpuClockController.LockGpuClocksCore(210, 1800, marker, _ => (false, "", "err", 1), () => statusOk, verifyDelayMs: 0);
            AssertEqual(false, r1.Success);
            AssertEqual(false, File.Exists(marker), "Marker must be deleted when initial lock fails");

            // Lock 1800 succeeds -> marker persisted with 1800
            GpuClockActionResult r2 = GpuClockController.LockGpuClocksCore(210, 1800, marker, _ => (true, "ok", "", 0), () => statusOk, verifyDelayMs: 0);
            AssertEqual(true, r2.Success);
            AssertEqual(1800, GpuClockController.LoadMarker(marker)?.MaxMHz);

            // Re-lock 1500 fails -> prior marker (1800) MUST be preserved!
            GpuClockActionResult r3 = GpuClockController.LockGpuClocksCore(210, 1500, marker, _ => (false, "", "err", 1), () => statusOk, verifyDelayMs: 0);
            AssertEqual(false, r3.Success);
            AssertEqual(true, File.Exists(marker), "Prior marker must be preserved when re-lock fails");
            AssertEqual(1800, GpuClockController.LoadMarker(marker)?.MaxMHz);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void HardwareReconciler_TurboPreservation_DoesNotClaimOrReleasePreExisting229()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault();
        var t0 = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);
        var turboEc = new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 229, AutoFanStatus = 0, StepFanStatus = 0 };
        var fanSafe = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);

        foreach (var ev in new[]
        {
            new GovernorEvaluation { State = GovernorState.Warning, PreviousState = GovernorState.Normal, StateChanged = true, Reason = "Warn" },
            new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Moderate, PreviousState = GovernorState.Warning, StateChanged = true, Reason = "Mod" },
            new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, PreviousState = GovernorState.Clamp, PreviousClampTier = GovernorClampTier.Moderate, StateChanged = true, Reason = "Hard" },
            new GovernorEvaluation { State = GovernorState.Warning, PreviousState = GovernorState.Clamp, PreviousClampTier = GovernorClampTier.Hard, StateChanged = true, Reason = "StepWarn" },
            new GovernorEvaluation { State = GovernorState.Normal, PreviousState = GovernorState.Warning, StateChanged = true, Reason = "Cool" }
        })
        {
            HardwareDesiredState d = HardwareDesiredStateResolver.Resolve(settings, true, fanSafe, ev, governorActionsArmed: true, managePowerPlan: true, externalTurboPreExisting: true);
            rec.Reconcile(d, turboEc, true, settings.BasePlanName, true, gccRunning: true, t0, ev);
            t0 = t0.AddSeconds(5);
        }

        AssertEqual(0, adapter.SetFixedFanDuties.Count, "Must never overwrite pre-existing Turbo 229");
        AssertEqual(0, adapter.ReleaseFixedFanCount, "Must never release pre-existing Turbo 229");
        AssertEqual(false, rec.FixedFanOverrideOwned);
        AssertTrue(adapter.WatchdogSyncs.Any(s => s.BaselineFixedFanStatus == 1 && !s.FixedFanOverrideOwned), "Watchdog baseline must record pre-existing Turbo=1");
    }

    private static void HardwareReconciler_ExternalFanDrift_DetectsAndReassertsWithCooldown()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault() with { SelectedFanProfile = FanProfileMode.Fixed, FixedFanDuty = 160 };
        var t0 = new DateTime(2026, 12, 20, 15, 10, 0, DateTimeKind.Utc);
        var fanSafe = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Fixed, 160);
        var normalEc = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 };
        HardwareDesiredState desired = HardwareDesiredStateResolver.Resolve(settings, true, fanSafe, null, governorActionsArmed: false, managePowerPlan: false, externalTurboPreExisting: false);

        rec.Reconcile(desired, normalEc, true, settings.BasePlanName, true, gccRunning: false, t0);
        AssertEqual(true, rec.FixedFanOverrideOwned);
        AssertEqual(1, adapter.SetFixedFanDuties.Count);

        // External GCC drops Fixed back to 0/141 after initial 3s EC settle -> re-asserts at +4s
        var driftedEc = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 141 };
        ReconcileResult r1 = rec.Reconcile(desired, driftedEc, true, settings.BasePlanName, true, gccRunning: true, t0.AddSeconds(4));
        AssertEqual(1, rec.ConsecutiveFanDriftCount);
        AssertTrue(r1.ExternalFanWarning?.Contains("GCC", StringComparison.OrdinalIgnoreCase) == true, "Expected GCC drift attribution");
        AssertEqual(2, adapter.SetFixedFanDuties.Count);

        // Second drift 1s later -> respects 3s cooldown (no duplicate write)
        rec.Reconcile(desired, driftedEc, true, settings.BasePlanName, true, gccRunning: true, t0.AddSeconds(5));
        AssertEqual(2, rec.ConsecutiveFanDriftCount);
        AssertEqual(2, adapter.SetFixedFanDuties.Count);

        // Drift 4s after previous re-assert -> re-asserts again
        rec.Reconcile(desired, driftedEc, true, settings.BasePlanName, true, gccRunning: true, t0.AddSeconds(8));
        AssertEqual(3, adapter.SetFixedFanDuties.Count);
        AssertEqual(160, adapter.SetFixedFanDuties[^1]);
    }

    private static void HardwareReconciler_StatelessAcDcCaps_AndTwoTierClampWithResume()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault();
        var t0 = new DateTime(2026, 12, 20, 15, 20, 0, DateTimeKind.Utc);
        var fanSafe = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var ec = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 };

        // Moderate Clamp on AC -> 2400/3000 + GPU 1800 + Fixed 229
        var modEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Moderate, StateChanged = true };
        HardwareDesiredState dModAc = HardwareDesiredStateResolver.Resolve(settings, true, fanSafe, modEv, true, true, false);
        rec.Reconcile(dModAc, ec, true, settings.BasePlanName, true, false, t0, modEv);
        AssertEqual(new CpuFreqCapProfile(2400, 3000), rec.AppliedCpuCaps);
        AssertEqual<int?>(1800, rec.AppliedGpuMaxMHz);
        AssertEqual(229, rec.AppliedFixedFanDuty);

        // Unplug Battery mid-Moderate -> stricter battery cap 2200/2800 wins!
        HardwareDesiredState dModDc = HardwareDesiredStateResolver.Resolve(settings, false, fanSafe, modEv, true, true, false);
        rec.OnPowerSourceChanged(dModDc, false, settings.BasePlanName, true, t0.AddSeconds(2));
        AssertEqual(new CpuFreqCapProfile(2200, 2800), rec.AppliedCpuCaps);

        // Escalate Hard Clamp on Battery -> 2000/2400 + GPU 1500
        var hardEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, PreviousState = GovernorState.Clamp, PreviousClampTier = GovernorClampTier.Moderate, StateChanged = true };
        HardwareDesiredState dHardDc = HardwareDesiredStateResolver.Resolve(settings, false, fanSafe, hardEv, true, true, false);
        rec.Reconcile(dHardDc, ec, false, settings.BasePlanName, true, false, t0.AddSeconds(4), hardEv);
        AssertEqual(new CpuFreqCapProfile(2000, 2400), rec.AppliedCpuCaps);
        AssertEqual<int?>(1500, rec.AppliedGpuMaxMHz);

        // Replug AC + System Resume -> re-syncs Fixed 229, AC 2000/2400, GPU 1500
        HardwareDesiredState dHardAc = HardwareDesiredStateResolver.Resolve(settings, true, fanSafe, hardEv, true, true, false);
        rec.OnSystemResume(dHardAc, ec, true, settings.BasePlanName, true, t0.AddSeconds(10));
        AssertEqual(new CpuFreqCapProfile(2000, 2400), rec.AppliedCpuCaps);
        AssertEqual<int?>(1500, rec.AppliedGpuMaxMHz);
        AssertTrue(adapter.SetFixedFanDuties.Count >= 2, "Resume with drifted EC must re-assert fixed fan 229");

        // Step down Hard -> Moderate -> Warning (restores BOTH AC & DC caps, resets GPU, keeps 229) -> Normal (releases fans)
        rec.Reconcile(dModAc, ec, true, settings.BasePlanName, true, false, t0.AddSeconds(15), modEv);
        AssertEqual(new CpuFreqCapProfile(2400, 3000), rec.AppliedCpuCaps);
        AssertEqual<int?>(1800, rec.AppliedGpuMaxMHz);

        var warnEv = new GovernorEvaluation { State = GovernorState.Warning, PreviousState = GovernorState.Clamp, PreviousClampTier = GovernorClampTier.Moderate, StateChanged = true };
        HardwareDesiredState dWarn = HardwareDesiredStateResolver.Resolve(settings, true, fanSafe, warnEv, true, true, false);
        rec.Reconcile(dWarn, ec, true, settings.BasePlanName, true, false, t0.AddSeconds(20), warnEv);
        AssertEqual(1, adapter.RestoredBothCaps.Count, "Warning step-down must restore BOTH AC and DC caps");
        AssertEqual(new CpuFreqCapProfile(2800, 3600), adapter.RestoredBothCaps[0].Ac);
        AssertEqual(new CpuFreqCapProfile(2200, 2800), adapter.RestoredBothCaps[0].Dc);
        AssertEqual(1, adapter.ResetGpuCount);
        AssertEqual(true, rec.FixedFanOverrideOwned);

        var normEv = new GovernorEvaluation { State = GovernorState.Normal, PreviousState = GovernorState.Warning, StateChanged = true };
        HardwareDesiredState dNorm = HardwareDesiredStateResolver.Resolve(settings, true, fanSafe, normEv, true, true, false);
        rec.Reconcile(dNorm, ec, true, settings.BasePlanName, true, false, t0.AddSeconds(25), normEv);
        AssertEqual(1, adapter.ReleaseFixedFanCount);
        AssertEqual(false, rec.FixedFanOverrideOwned);
    }

    private static void HardwareReconciler_InvertedDynamicBoostRestore_AndEcFanModes()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var t0 = new DateTime(2026, 12, 20, 15, 30, 0, DateTimeKind.Utc);
        var baseEc = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, AutoFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = 0 };

        // Performance + DynamicBoostOff=true -> owns inverted DynamicBoost (baseline getter = 0)
        var sPerf = AppSettingsV2.CreateDefault() with { PerformanceDisableDynamicBoost = true };
        var fsPerf = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sPerf, true, fsPerf, null, false, false, false), baseEc, true, sPerf.BasePlanName, true, false, t0);
        AssertEqual(true, rec.DynamicBoostOverrideOwned);
        AssertEqual(0, rec.BaselineDynamicBoostStatus);
        AssertEqual(1, adapter.DynamicBoostOffCalls.Count);

        // Switch to Balanced -> restores DynamicBoost using baseline getter 0 + locks GPU 2100 MHz
        var sBal = sPerf with { SelectedPowerProfile = PowerProfileId.Balanced };
        var fsBal = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Balanced, FanProfileMode.Normal, 180);
        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sBal, true, fsBal, null, false, false, false), baseEc, true, sBal.BasePlanName, true, false, t0.AddSeconds(2));
        AssertEqual(false, rec.DynamicBoostOverrideOwned);
        AssertEqual((byte)0, adapter.RestoredDynamicBoostBaselines[0]);
        AssertEqual<int?>(2100, rec.AppliedGpuMaxMHz);

        // Cycle fan modes: Auto -> Step -> Quiet (Efficiency) -> Fixed(103) -> Normal
        var sEff = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Efficiency };
        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sEff, true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Auto, 103), null, false, false, false), baseEc, true, sEff.BasePlanName, true, false, t0.AddSeconds(4));
        AssertEqual(true, rec.AutoFanOverrideOwned);

        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sEff, true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Step, 103), null, false, false, false), baseEc, true, sEff.BasePlanName, true, false, t0.AddSeconds(6));
        AssertEqual(false, rec.AutoFanOverrideOwned);
        AssertEqual(true, rec.StepFanOverrideOwned);

        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sEff, true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Quiet, 103), null, false, false, false), baseEc, true, sEff.BasePlanName, true, false, t0.AddSeconds(8));
        AssertEqual(false, rec.StepFanOverrideOwned);
        AssertEqual(true, rec.NvThermalTargetOverrideOwned);

        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sEff, true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Fixed, 103), null, false, false, false), baseEc, true, sEff.BasePlanName, true, false, t0.AddSeconds(10));
        AssertEqual(false, rec.NvThermalTargetOverrideOwned);
        AssertEqual(true, rec.FixedFanOverrideOwned);
        AssertEqual(103, rec.AppliedFixedFanDuty);

        rec.Reconcile(HardwareDesiredStateResolver.Resolve(sEff, true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Efficiency, FanProfileMode.Normal, 103), null, false, false, false), baseEc, true, sEff.BasePlanName, true, false, t0.AddSeconds(15));
        AssertEqual(false, rec.FixedFanOverrideOwned);
        AssertEqual(false, rec.AutoFanOverrideOwned);
        AssertEqual(false, rec.StepFanOverrideOwned);
        AssertEqual(false, rec.NvThermalTargetOverrideOwned);
    }

    private static void HardwareReconciler_RelockGpuFailure_RetainsPriorLockOwnership()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault();
        var t0 = new DateTime(2026, 12, 20, 15, 40, 0, DateTimeKind.Utc);
        var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var ec = new EcTelemetry { IsAvailable = true };

        var modEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Moderate, StateChanged = true };
        rec.Reconcile(HardwareDesiredStateResolver.Resolve(settings, true, fs, modEv, true, true, false), ec, true, settings.BasePlanName, true, false, t0, modEv);
        AssertEqual(true, rec.GpuLockApplied);
        AssertEqual<int?>(1800, rec.AppliedGpuMaxMHz);

        // Fail re-lock to 1500 -> MUST retain ownership & 1800 ceiling!
        adapter.FailGpuLockMaxMHz = 1500;
        var hardEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, PreviousState = GovernorState.Clamp, PreviousClampTier = GovernorClampTier.Moderate, StateChanged = true };
        ReconcileResult res = rec.Reconcile(HardwareDesiredStateResolver.Resolve(settings, true, fs, hardEv, true, true, false), ec, true, settings.BasePlanName, true, false, t0.AddSeconds(5), hardEv);
        AssertEqual(true, rec.GpuLockApplied);
        AssertEqual<int?>(1800, rec.AppliedGpuMaxMHz);
        AssertEqual(true, adapter.WatchdogSyncs[^1].GpuClocksLocked);
        AssertTrue(res.GpuLockWarning?.Contains("retaining prior lock", StringComparison.OrdinalIgnoreCase) == true, $"Expected retention warning, got {res.GpuLockWarning}");
    }

    private static void HardwareReconciler_FailsafeRelease_SensorFaultWatchdogDeathAndRestoreOrder()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault() with { PerformanceDisableDynamicBoost = true };
        var t0 = new DateTime(2026, 12, 20, 15, 50, 0, DateTimeKind.Utc);
        var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var ec = new EcTelemetry { IsAvailable = true, DynamicBoostStatus = 0 };

        var hardEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, StateChanged = true };
        rec.Reconcile(HardwareDesiredStateResolver.Resolve(settings, true, fs, hardEv, true, true, false), ec, true, settings.BasePlanName, true, false, t0, hardEv);
        adapter.CallOrder.Clear();

        // SensorFault restores in exact safe order: GPU -> CPU AC+DC -> FixedFans -> DynamicBoost
        var faultEv = new GovernorEvaluation { State = GovernorState.SensorFault, PreviousState = GovernorState.Clamp, StateChanged = true, Reason = "CPU read missing" };
        ReconcileResult faultRes = rec.Reconcile(HardwareDesiredStateResolver.Resolve(settings, true, fs, faultEv, true, true, false), ec, true, settings.BasePlanName, true, false, t0.AddSeconds(5), faultEv);
        AssertEqual(true, faultRes.IsCriticalAlert);
        AssertEqual(false, rec.HasAnyOwnedOverride);
        int iGpu = adapter.CallOrder.FindIndex(c => c == "ResetGpuClocks");
        int iCpu = adapter.CallOrder.FindIndex(c => c.StartsWith("ApplyProfileBothSources", StringComparison.Ordinal));
        int iFan = adapter.CallOrder.FindIndex(c => c == "ReleaseFixedFans");
        int iDyn = adapter.CallOrder.FindIndex(c => c.StartsWith("RestoreDynamicBoost", StringComparison.Ordinal));
        AssertTrue(iGpu >= 0 && iCpu > iGpu && iFan > iCpu && iDyn > iFan, $"Unexpected restore order: {string.Join(" -> ", adapter.CallOrder)}");

        // OnWatchdogDiedUnexpectedly skips reclaiming plan when original plan is already active
        rec.Reconcile(HardwareDesiredStateResolver.Resolve(settings, true, fs, hardEv, true, true, false), ec, true, settings.BasePlanName, true, false, t0.AddSeconds(15), hardEv);
        adapter.ActivePlanGuid = adapter.OriginalGuid;
        adapter.CallOrder.Clear();
        ReconcileResult wdRes = rec.OnWatchdogDiedUnexpectedly(new CpuFreqCapProfile(2800, 3600), new CpuFreqCapProfile(2200, 2800), settings.BasePlanName);
        AssertEqual(true, wdRes.IsCriticalAlert);
        AssertEqual(false, rec.HasAnyOwnedOverride);
        AssertTrue(adapter.CallOrder.Contains("ResetGpuClocks"), "Watchdog death must reset GPU");
        AssertTrue(adapter.CallOrder.Contains("ReleaseFixedFans"), "Watchdog death must release fixed fans");
        AssertTrue(!adapter.CallOrder.Any(c => c.StartsWith("ApplyProfileBothSources", StringComparison.Ordinal)), "Watchdog death must not reclaim managed plan when original scheme is active");
    }

    private static void WatchdogSupervisor_UnifiedActivationHeartbeatGatingAndUnexpectedDeath()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-wd-sup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string statePath = Path.Combine(dir, "watchdog-state.json");
            string hbPath = Path.Combine(dir, "watchdog-hb.txt");
            var fakeProc = new FakeWatchdogController();
            var t0 = new DateTime(2026, 12, 20, 16, 0, 0, DateTimeKind.Utc);
            var sup = new WatchdogSupervisor(fakeProc, statePath, hbPath, "mock-watchdog.exe", Environment.ProcessId, t0, timeoutMs: 30000, maxLoopStallSec: 15.0);

            // Non-governor override (Balanced GPU 2100 MHz with Governor disarmed) STILL activates watchdog!
            var sBal = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Balanced };
            HardwareDesiredState d = HardwareDesiredStateResolver.Resolve(sBal, true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Balanced, FanProfileMode.Normal, 180), null, governorActionsArmed: false, managePowerPlan: false, externalTurboPreExisting: false);
            AssertEqual(true, d.NeedsWatchdog);

            var own = new WatchdogOwnershipSnapshot(0, 0, 0, 0, 0, false, false, false, false, false, GpuClocksLocked: true);
            AssertEqual(true, sup.EnsureRunningForOverrides(d.NeedsWatchdog, own, null, null, t0, out string? err), $"Start failed: {err}");
            AssertEqual(1, fakeProc.StartCount);
            AssertEqual(true, File.Exists(statePath));
            AssertEqual(true, WatchdogProtocol.LoadState(statePath)?.GpuClocksLocked);

            // Heartbeat gating: 10s stall passes, 16s..40s stall stops pulsing
            AssertEqual(true, sup.TryPulseHeartbeat(t0.AddSeconds(10)));
            AssertEqual(false, sup.TryPulseHeartbeat(t0.AddSeconds(16)));
            AssertEqual(false, sup.TryPulseHeartbeat(t0.AddSeconds(40)));
            sup.RecordLoopCompleted(t0.AddSeconds(41));
            AssertEqual(true, sup.TryPulseHeartbeat(t0.AddSeconds(42)));

            // Unexpected exit detected exactly once
            fakeProc.IsAlive = false;
            AssertEqual(true, sup.CheckUnexpectedDeath());
            AssertEqual(false, sup.CheckUnexpectedDeath());

            // Restart + clean teardown removes state/bak/heartbeat files
            AssertEqual(true, sup.EnsureRunningForOverrides(true, own, null, null, t0.AddSeconds(50), out _));
            AssertEqual(true, sup.EnsureRunningForOverrides(false, own, null, null, t0.AddSeconds(55), out _));
            AssertEqual(1, fakeProc.StopCount);
            AssertEqual(false, File.Exists(statePath));
            AssertEqual(false, File.Exists(statePath + ".bak"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void EcWriteMutex_WatchdogBoundedWaitProceedsWhenHeldByHungWriterAndHandlesAbandonment()
    {
        // 1. Hung writer holds mutex -> watchdog waits bounded time (~250ms), logs loudly, and proceeds with restore
        string hungName = UniqueTestMutex();
        using var heldEvent = new ManualResetEventSlim(false);
        using var releaseEvent = new ManualResetEventSlim(false);
        var holder = new Thread(() =>
        {
            using var m = new Mutex(false, hungName);
            m.WaitOne();
            heldEvent.Set();
            releaseEvent.Wait();
            m.ReleaseMutex();
        }) { IsBackground = true };
        holder.Start();
        AssertTrue(heldEvent.Wait(2000), "Holder thread failed to acquire mutex");

        try
        {
            var logs = new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool restoreRan = false;
            EcMutexAcquireOutcome outcome = EcWriteMutex.RunWithBoundedRestoreLock(
                hungName,
                timeoutMs: 250,
                logs.Add,
                oc =>
                {
                    restoreRan = true;
                    return oc;
                });
            sw.Stop();

            AssertEqual(EcMutexAcquireOutcome.TimedOutProceeding, outcome);
            AssertEqual(true, restoreRan, "Watchdog restore MUST still execute when writer hangs");
            AssertTrue(sw.ElapsedMilliseconds < 1500, $"Expected bounded wait (<1500ms), took {sw.ElapsedMilliseconds}ms");
            AssertTrue(logs.Any(l => l.Contains("hung writer", StringComparison.OrdinalIgnoreCase)), $"Expected hung-writer warning log, got: {string.Join(" | ", logs)}");
        }
        finally
        {
            releaseEvent.Set();
            holder.Join(2000);
        }

        // 2. Abandoned mutex (previous writer exited without releasing) -> caught, logged, restore executes
        string abName = UniqueTestMutex();
        var abandoner = new Thread(() =>
        {
            var m = new Mutex(false, abName);
            m.WaitOne();
            // Intentionally exit thread without calling ReleaseMutex()
        }) { IsBackground = true };
        abandoner.Start();
        abandoner.Join(2000);

        var abLogs = new List<string>();
        bool abRestoreRan = false;
        EcMutexAcquireOutcome abOutcome = EcWriteMutex.RunWithBoundedRestoreLock(
            abName,
            timeoutMs: 500,
            abLogs.Add,
            oc =>
            {
                abRestoreRan = true;
                return oc;
            });
        AssertEqual(EcMutexAcquireOutcome.AcquiredAfterAbandon, abOutcome);
        AssertEqual(true, abRestoreRan);
        AssertTrue(abLogs.Any(l => l.Contains("ABANDONED", StringComparison.OrdinalIgnoreCase)), $"Expected abandoned-mutex log, got: {string.Join(" | ", abLogs)}");

        // 3. Local fallback warning is loud and explicit
        string warn = EcWriteMutex.FormatLocalFallbackWarning(@"Global\Heimdall_WmiEcWriteLock", @"Local\Heimdall_WmiEcWriteLock", "Access denied");
        AssertTrue(warn.Contains("WARNING", StringComparison.Ordinal) && warn.Contains("Local", StringComparison.Ordinal) && warn.Contains("degraded", StringComparison.OrdinalIgnoreCase), $"Unexpected fallback warning: {warn}");
    }

    private static void FanReleaseLadder_StagedStepDownWithSlopeGuardAnd180sRetriggerHold()
    {
        var ladder = new FanReleaseLadderTracker();
        var cfg = new GovernorConfig();
        var settings = new FanReleaseLadderSettings
        {
            Enabled = true,
            Rung1FixedDuty = 183,
            Rung2FixedDuty = 160,
            RungHoldSec = 45.0,
            MaxStepDownSlopeCPerSec = 0.05,
            RetriggerWindowSec = 180.0,
            RetriggerClearHoldSec = 60.0,
            RetriggerClearCpuC = 74.0,
            RetriggerClearGpuC = 68.0,
            RetriggerClearGpuPowerW = 40.0
        };
        var t0 = new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);

        GovernorEvaluation Ev(GovernorState st, double cpu, double gpu, double slope = 0.0) => new()
        {
            State = st,
            Cpu = new ChannelTrend((int)cpu, cpu, slope, cpu, 10),
            Gpu = new ChannelTrend((int)gpu, gpu, slope, gpu, 10)
        };

        // Warning -> Normal enters Rung1 (183 plain fixed duty)
        AssertEqual<int?>(null, ladder.Evaluate(t0, Ev(GovernorState.Warning, 88, 72), true, false, 90.0, settings, cfg));
        AssertEqual(FanReleaseLadderRung.WarningMax, ladder.CurrentRung);
        AssertEqual<int?>(183, ladder.Evaluate(t0.AddSeconds(1), Ev(GovernorState.Normal, 72, 70, 0.0), true, false, 70.0, settings, cfg));
        AssertEqual(FanReleaseLadderRung.Rung1, ladder.CurrentRung);

        // Rising slope (+0.10C/s > 0.05) blocks step-down even after 60s below 75C
        for (int s = 2; s <= 62; s++)
            AssertEqual<int?>(183, ladder.Evaluate(t0.AddSeconds(s), Ev(GovernorState.Normal, 72, 70, 0.10), true, false, 70.0, settings, cfg));

        // Stable cool (slope <= 0.05): holds 44s, steps down 183 -> 160 at 45s
        DateTime tStable = t0.AddSeconds(63);
        AssertEqual<int?>(183, ladder.Evaluate(tStable, Ev(GovernorState.Normal, 72, 70, 0.0), true, false, 70.0, settings, cfg));
        AssertEqual<int?>(183, ladder.Evaluate(tStable.AddSeconds(44), Ev(GovernorState.Normal, 72, 70, 0.0), true, false, 70.0, settings, cfg));
        AssertEqual<int?>(160, ladder.Evaluate(tStable.AddSeconds(45), Ev(GovernorState.Normal, 72, 70, 0.0), true, false, 70.0, settings, cfg));
        AssertEqual(FanReleaseLadderRung.Rung2, ladder.CurrentRung);

        // Re-trigger Warning within 180s -> latches anti-oscillation hold!
        DateTime tRetrig = tStable.AddSeconds(60);
        AssertEqual<int?>(null, ladder.Evaluate(tRetrig, Ev(GovernorState.Warning, 88, 81, 0.3), true, false, 92.0, settings, cfg));
        AssertEqual(true, ladder.AntiOscillationHoldActive);
        AssertEqual<int?>(183, ladder.Evaluate(tRetrig.AddSeconds(10), Ev(GovernorState.Normal, 76, 72, 0.0), true, false, 88.0, settings, cfg));
        // Stays held at 183 even after 90s while load is 88W and temps > 74/68
        AssertEqual<int?>(183, ladder.Evaluate(tRetrig.AddSeconds(100), Ev(GovernorState.Normal, 76, 72, 0.0), true, false, 88.0, settings, cfg));
        AssertEqual(true, ladder.AntiOscillationHoldActive);

        // Low GPU power (<40W) for 60s clears anti-oscillation hold, then 45s -> 160 -> 45s -> firmware (null)
        DateTime tCool = tRetrig.AddSeconds(105);
        AssertEqual<int?>(183, ladder.Evaluate(tCool, Ev(GovernorState.Normal, 70, 62, 0.0), true, false, 15.0, settings, cfg));
        AssertEqual<int?>(183, ladder.Evaluate(tCool.AddSeconds(60), Ev(GovernorState.Normal, 70, 62, 0.0), true, false, 15.0, settings, cfg));
        AssertEqual(false, ladder.AntiOscillationHoldActive);
        AssertEqual<int?>(183, ladder.Evaluate(tCool.AddSeconds(61), Ev(GovernorState.Normal, 70, 62, 0.0), true, false, 15.0, settings, cfg));
        AssertEqual<int?>(160, ladder.Evaluate(tCool.AddSeconds(106), Ev(GovernorState.Normal, 70, 62, 0.0), true, false, 15.0, settings, cfg));
        AssertEqual<int?>(160, ladder.Evaluate(tCool.AddSeconds(107), Ev(GovernorState.Normal, 70, 62, 0.0), true, false, 15.0, settings, cfg));
        AssertEqual<int?>(null, ladder.Evaluate(tCool.AddSeconds(152), Ev(GovernorState.Normal, 70, 62, 0.0), true, false, 15.0, settings, cfg));
        AssertEqual(FanReleaseLadderRung.None, ladder.CurrentRung);

        // SensorFault and external Turbo reset ladder immediately
        ladder.Evaluate(t0, Ev(GovernorState.Warning, 88, 72), true, false, 90.0, settings, cfg);
        ladder.Evaluate(t0.AddSeconds(1), Ev(GovernorState.Normal, 70, 60), true, false, 20.0, settings, cfg);
        AssertEqual(FanReleaseLadderRung.Rung1, ladder.CurrentRung);
        AssertEqual<int?>(null, ladder.Evaluate(t0.AddSeconds(2), Ev(GovernorState.SensorFault, 70, 60), true, false, 20.0, settings, cfg));
        AssertEqual(FanReleaseLadderRung.None, ladder.CurrentRung);
    }

    private static void AppCoordinator_UnifiedWatchdogOnNonGovernorProfileWritesAndFullLifecycle()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-coord-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string statePath = Path.Combine(dir, "wd-state.json");
            string hbPath = Path.Combine(dir, "wd-hb.txt");
            var fakeWd = new FakeWatchdogController();
            var adapter = new FakeReconcilerAdapter();
            var t0 = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);
            var wd = new WatchdogSupervisor(fakeWd, statePath, hbPath, "mock-wd.exe", Environment.ProcessId, t0, timeoutMs: 10000);
            using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
            using var coord = new AppCoordinator(AppSettingsV2.CreateDefault(), rec, wd, statePath);

            var ecIdle = new EcTelemetry { IsAvailable = true, CpuTempC = 55, GpuTempC = 45, FixedFanStatus = 0, StepFanStatus = 0, AutoFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = 0 };
            var gpuIdle = new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 12.0 };

            // 1. Governor Actions OFF: switch to Balanced (2100 MHz GPU) + Step fans -> watchdog MUST start!
            coord.UpdateSettings(coord.Settings with { SelectedPowerProfile = PowerProfileId.Balanced, SelectedFanProfile = FanProfileMode.Step }, persist: false);
            coord.Tick(t0, ecIdle, gpuIdle, null, ecIdle, gpuIdle, null, onAc: true, gccRunning: false, doResumeResync: false);
            AssertEqual(true, coord.IsGovernorArmed == false);
            AssertEqual(true, coord.Watchdog.IsRunning, "Watchdog must be live for non-governor profile writes");
            AssertEqual(true, coord.Reconciler.GpuLockApplied);
            AssertEqual<int?>(2100, coord.Reconciler.AppliedGpuMaxMHz);
            AssertEqual(true, coord.Reconciler.StepFanOverrideOwned);

            // Switch back to Performance + Normal -> releases GPU & Step fan and cleanly stops watchdog
            coord.UpdateSettings(coord.Settings with { SelectedPowerProfile = PowerProfileId.Performance, SelectedFanProfile = FanProfileMode.Normal }, persist: false);
            coord.Tick(t0.AddSeconds(2), ecIdle, gpuIdle, null, ecIdle, gpuIdle, null, onAc: true, gccRunning: false, doResumeResync: false);
            AssertEqual(false, coord.Reconciler.HasAnyOwnedOverride);
            AssertEqual(false, coord.Watchdog.IsRunning, "Watchdog must stop cleanly when no overrides remain");

            // 2. Governor Actions ON: Warning -> Clamp(Hard) -> Cool -> Ladder(183) -> unexpected watchdog death
            AssertEqual(true, coord.ArmGovernor(adapter.ManagedGuid, adapter.OriginalGuid, ecIdle, t0.AddSeconds(5), out string? armErr), $"Arm failed: {armErr}");
            AssertEqual(true, coord.Watchdog.IsRunning);

            var ecWarn = ecIdle with { CpuTempC = 89, GpuTempC = 72 };
            coord.Tick(t0.AddSeconds(6), ecIdle, gpuIdle, null, ecWarn, gpuIdle with { TempC = 72, PowerWatts = 80.0 }, null, true, false, false);
            coord.Tick(t0.AddSeconds(7), ecIdle, gpuIdle, null, ecWarn, gpuIdle with { TempC = 72, PowerWatts = 80.0 }, null, true, false, false);
            AssertEqual(GovernorState.Warning, coord.Governor.State);
            AssertEqual(229, coord.Reconciler.AppliedFixedFanDuty);

            // Severe overshoot -> Hard Clamp
            var ecHard = ecIdle with { CpuTempC = 99, GpuTempC = 89 };
            for (int i = 8; i <= 10; i++)
                coord.Tick(t0.AddSeconds(i), ecIdle, gpuIdle, null, ecHard, gpuIdle with { TempC = 89, PowerWatts = 110.0 }, null, true, false, false);
            AssertEqual(GovernorState.Clamp, coord.Governor.State);
            AssertEqual(GovernorClampTier.Hard, coord.Governor.ClampTier);
            AssertEqual<int?>(1500, coord.Reconciler.AppliedGpuMaxMHz);
            AssertEqual(new CpuFreqCapProfile(2000, 2400), coord.Reconciler.AppliedCpuCaps);

            // Unexpected watchdog death mid-Clamp -> disarms & restores overrides
            fakeWd.IsAlive = false;
            CoordinatorTickResult deadTick = coord.Tick(t0.AddSeconds(11), ecIdle, gpuIdle, null, ecHard, gpuIdle with { TempC = 89 }, null, true, false, false);
            AssertEqual(true, deadTick.WatchdogDiedUnexpectedly);
            AssertEqual(false, coord.IsGovernorArmed);
            AssertEqual(false, coord.Reconciler.HasAnyOwnedOverride);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsV2_PersistsConfigurableFanReleaseLadderSettings()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-v2-ladder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "settings.json");
            AppSettingsV2 input = AppSettingsV2.CreateDefault() with
            {
                FanReleaseLadder = new FanReleaseLadderSettings
                {
                    Enabled = true,
                    Rung1FixedDuty = 175,
                    Rung2FixedDuty = 200, // invalid > Rung1 -> clamped down to 175
                    RungHoldSec = 5.0,    // below 15s -> clamped to 15s
                    MaxStepDownSlopeCPerSec = 0.04,
                    RetriggerWindowSec = 240.0
                }
            };
            AppSettingsStore.SaveV2(input, path);
            AppSettingsV2 loaded = AppSettingsStore.LoadV2(path);
            AssertEqual(true, loaded.FanReleaseLadder.Enabled);
            AssertEqual(175, loaded.FanReleaseLadder.Rung1FixedDuty);
            AssertEqual(175, loaded.FanReleaseLadder.Rung2FixedDuty);
            AssertEqual(15.0, loaded.FanReleaseLadder.RungHoldSec);
            AssertEqual(0.04, loaded.FanReleaseLadder.MaxStepDownSlopeCPerSec);
            AssertEqual(240.0, loaded.FanReleaseLadder.RetriggerWindowSec);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void HardwareDesiredStateResolver_FanPrecedenceHigherDutyAlwaysWins()
    {
        var normEv = new GovernorEvaluation { State = GovernorState.Normal };
        var warnEv = new GovernorEvaluation { State = GovernorState.Warning };
        var faultEv = new GovernorEvaluation { State = GovernorState.SensorFault };

        // 1. User Fixed(200) on Performance MUST NOT be lowered by ladder 183 or 160
        var sUser200 = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Performance, SelectedFanProfile = FanProfileMode.Fixed, FixedFanDuty = 200 };
        var fs200 = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Fixed, 200);
        AssertEqual<int?>(200, HardwareDesiredStateResolver.Resolve(sUser200, true, fs200, normEv, true, true, false, activeLadderFixedDuty: 183).DesiredFixedFanDuty);
        AssertEqual<int?>(200, HardwareDesiredStateResolver.Resolve(sUser200, true, fs200, normEv, true, true, false, activeLadderFixedDuty: 160).DesiredFixedFanDuty);

        // 2. User Fixed(100) on Performance -> static floor 160; ladder 183 wins over 160; ladder 160 ties 160
        var sUser100 = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Performance, SelectedFanProfile = FanProfileMode.Fixed, FixedFanDuty = 100 };
        var fs100 = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Fixed, 100);
        AssertEqual<int?>(160, HardwareDesiredStateResolver.Resolve(sUser100, true, fs100, normEv, true, true, false, activeLadderFixedDuty: null).DesiredFixedFanDuty);
        AssertEqual<int?>(160, HardwareDesiredStateResolver.Resolve(sUser100, true, fs100, normEv, true, true, false, activeLadderFixedDuty: 160).DesiredFixedFanDuty);
        AssertEqual<int?>(183, HardwareDesiredStateResolver.Resolve(sUser100, true, fs100, normEv, true, true, false, activeLadderFixedDuty: 183).DesiredFixedFanDuty);

        // 3. User Fixed(89) on Efficiency + Dynamic Thermal Floor active (160) -> 160; + ladder 183 -> 183
        var sEff89 = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Efficiency, SelectedFanProfile = FanProfileMode.Fixed, FixedFanDuty = 89 };
        var fsEffDyn = new FanSafetyResolution(PowerProfileId.Efficiency, FanProfileMode.Fixed, FanProfileMode.Fixed, 89, 160, false, true, true, "dynamic 160");
        AssertEqual<int?>(160, HardwareDesiredStateResolver.Resolve(sEff89, true, fsEffDyn, normEv, true, true, false, activeLadderFixedDuty: null).DesiredFixedFanDuty);
        AssertEqual<int?>(183, HardwareDesiredStateResolver.Resolve(sEff89, true, fsEffDyn, normEv, true, true, false, activeLadderFixedDuty: 183).DesiredFixedFanDuty);

        // 4. User Step / Auto / Quiet on Cool + ladder 183 -> Fixed(183); Warning -> Fixed(229); SensorFault -> Normal release
        foreach (FanProfileMode m in new[] { FanProfileMode.Step, FanProfileMode.Auto, FanProfileMode.Quiet })
        {
            var sCool = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Cool, SelectedFanProfile = m };
            var fsCool = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Cool, m, 103);
            HardwareDesiredState dLad = HardwareDesiredStateResolver.Resolve(sCool, true, fsCool, normEv, true, true, false, activeLadderFixedDuty: 183);
            AssertEqual(FanProfileMode.Fixed, dLad.DesiredFanMode);
            AssertEqual<int?>(183, dLad.DesiredFixedFanDuty);

            HardwareDesiredState dWarn = HardwareDesiredStateResolver.Resolve(sCool, true, fsCool, warnEv, true, true, false, activeLadderFixedDuty: 183);
            AssertEqual<int?>(229, dWarn.DesiredFixedFanDuty);

            HardwareDesiredState dFault = HardwareDesiredStateResolver.Resolve(sCool, true, fsCool, faultEv, true, true, false, activeLadderFixedDuty: 183);
            AssertEqual(true, dFault.ForceFailsafeRelease);
            AssertEqual(FanProfileMode.Normal, dFault.DesiredFanMode);
        }

        // 5. External Turbo 229 during Warning -> preserved without claiming fan ownership
        var dTurbo = HardwareDesiredStateResolver.Resolve(AppSettingsV2.CreateDefault(), true, ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180), warnEv, true, true, externalTurboPreExisting: true);
        AssertEqual(true, dTurbo.PreserveExternalTurbo);
        AssertEqual(false, dTurbo.ClaimFixedFanOwnership);
    }

    private static void HardwareReconciler_LadderDutyTransitionsRaiseZeroFalseExternalFanDrift()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault();
        var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var normEv = new GovernorEvaluation { State = GovernorState.Normal };
        var warnEv = new GovernorEvaluation { State = GovernorState.Warning };
        var t0 = new DateTime(2026, 12, 20, 19, 0, 0, DateTimeKind.Utc);

        HardwareDesiredState D(GovernorEvaluation ev, int? ladderDuty) =>
            HardwareDesiredStateResolver.Resolve(settings, true, fs, ev, governorActionsArmed: true, managePowerPlan: true, externalTurboPreExisting: false, activeLadderFixedDuty: ladderDuty);

        void AssertNoDrift(ReconcileResult r, string step)
        {
            AssertEqual(0, rec.ConsecutiveFanDriftCount, $"False drift count during {step}");
            AssertEqual<string?>(null, r.ExternalFanWarning, $"False ExternalFanWarning during {step}: {r.ExternalFanWarning}");
            AssertEqual<string?>(null, rec.LastExternalFanWarning, $"False LastExternalFanWarning during {step}");
            AssertTrue(!r.AuditNotes.Any(n => n.Contains("EXTERNAL FAN DRIFT", StringComparison.OrdinalIgnoreCase)),
                $"False EXTERNAL FAN DRIFT audit note during {step}: {string.Join(" | ", r.AuditNotes)}");
        }

        // Warning -> 229
        AssertNoDrift(rec.Reconcile(D(warnEv, null), new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 }, true, settings.BasePlanName, true, false, t0, warnEv), "enter 229");
        AssertEqual(229, rec.AppliedFixedFanDuty);

        // Transition 229 -> 183 (EC still reports 229 on transition tick + 1s settle grace)
        AssertNoDrift(rec.Reconcile(D(normEv, 183), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 229 }, true, settings.BasePlanName, true, false, t0.AddSeconds(10), normEv), "229->183 transition");
        AssertEqual(183, rec.AppliedFixedFanDuty);
        AssertNoDrift(rec.Reconcile(D(normEv, 183), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 229 }, true, settings.BasePlanName, true, false, t0.AddSeconds(11), normEv), "229->183 settle grace");

        // Transition 183 -> 160 (EC still reports 183 on transition tick + 1s settle grace)
        AssertNoDrift(rec.Reconcile(D(normEv, 160), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 183 }, true, settings.BasePlanName, true, false, t0.AddSeconds(55), normEv), "183->160 transition");
        AssertEqual(160, rec.AppliedFixedFanDuty);
        AssertNoDrift(rec.Reconcile(D(normEv, 160), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 183 }, true, settings.BasePlanName, true, false, t0.AddSeconds(56), normEv), "183->160 settle grace");

        // Re-trigger 160 -> 229 (EC still reports 160) -> back to 183
        AssertNoDrift(rec.Reconcile(D(warnEv, null), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 160 }, true, settings.BasePlanName, true, false, t0.AddSeconds(70), warnEv), "160->229 re-trigger");
        AssertEqual(229, rec.AppliedFixedFanDuty);
        AssertNoDrift(rec.Reconcile(D(normEv, 183), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 229 }, true, settings.BasePlanName, true, false, t0.AddSeconds(100), normEv), "229->183 second step");
        AssertEqual(183, rec.AppliedFixedFanDuty);

        // REAL external drift after settle window -> MUST detect and re-assert 183!
        ReconcileResult realDrift = rec.Reconcile(D(normEv, 183), new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 141 }, true, settings.BasePlanName, true, gccRunning: true, t0.AddSeconds(105), normEv);
        AssertEqual(1, rec.ConsecutiveFanDriftCount);
        AssertTrue(realDrift.ExternalFanWarning?.Contains("GCC", StringComparison.OrdinalIgnoreCase) == true, "Expected real external drift warning");
        AssertEqual(183, adapter.SetFixedFanDuties[^1]);

        // Failed Fixed duty transition (183 -> 160) MUST retain ownership and prior duty 183
        adapter.FailFixedFanDuty = 160;
        rec.Reconcile(D(normEv, 160), new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 183 }, true, settings.BasePlanName, true, false, t0.AddSeconds(150), normEv);
        AssertEqual(true, rec.FixedFanOverrideOwned, "Failed Fixed transition must retain ownership");
        AssertEqual(183, rec.AppliedFixedFanDuty, "Failed Fixed transition must retain prior duty 183");
    }

    private static void HardwareReconciler_DeterministicPauseHookFiresAfterWriteAheadAndBeforeWrite()
    {
        var adapter = new FakeReconcilerAdapter();
        string? observedTarget = null;
        int syncCountAtPause = -1;
        int gpuCallsAtPause = -1;
        int fanCallsAtPause = -1;
        WatchdogOwnershipSnapshot? snapshotAtPause = null;

        using var rec = new HardwareReconciler(
            adapter,
            UniqueTestMutex(),
            beforeFirstHardwareWriteHook: target =>
            {
                if (observedTarget != null) return;
                observedTarget = target;
                syncCountAtPause = adapter.WatchdogSyncs.Count;
                gpuCallsAtPause = adapter.LockedGpu.Count;
                fanCallsAtPause = adapter.SetFixedFanDuties.Count;
                snapshotAtPause = adapter.WatchdogSyncs.Count > 0 ? adapter.WatchdogSyncs[^1] : null;
            });

        var settings = AppSettingsV2.CreateDefault() with
        {
            SelectedPowerProfile = PowerProfileId.Balanced,
            SelectedFanProfile = FanProfileMode.Fixed,
            FixedFanDuty = 160
        };
        var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Balanced, FanProfileMode.Fixed, 160);
        var normEv = new GovernorEvaluation { State = GovernorState.Normal };
        HardwareDesiredState desired = HardwareDesiredStateResolver.Resolve(
            settings, true, fs, normEv, governorActionsArmed: false, managePowerPlan: false, externalTurboPreExisting: false, activeLadderFixedDuty: null);

        rec.Reconcile(desired, new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 }, true, settings.BasePlanName, true, false, DateTime.UtcNow, normEv);

        AssertEqual("LockGpuClocks", observedTarget, "Expected pause hook on LockGpuClocks before first hardware write");
        AssertTrue(syncCountAtPause >= 1, "Write-ahead watchdog sync must occur BEFORE pause hook");
        AssertEqual(0, gpuCallsAtPause, "GPU lock must NOT have been called when pause hook fired");
        AssertEqual(0, fanCallsAtPause, "SetFixedFans must NOT have been called when pause hook fired");
        AssertTrue(snapshotAtPause != null && snapshotAtPause.GpuClocksLocked, "Write-ahead snapshot must mark GpuClocksLocked=true");

        // Verify failsafe restore succeeds cleanly from the write-ahead state even when nothing was written yet
        var fakeOps = new FakeFailsafeHardwareOps();
        var wdState = new WatchdogState
        {
            GpuClocksLocked = snapshotAtPause!.GpuClocksLocked,
            FixedFanOverrideOwned = snapshotAtPause.FixedFanOverrideOwned,
            BaselineFixedFanStatus = snapshotAtPause.BaselineFixedFanStatus
        };
        var restoreLogs = new List<string>();
        FailsafeRestoreResult restoreRes = HardwareFailsafeRestorer.Restore(wdState, Path.Combine(Path.GetTempPath(), "dummy-write-ahead.json"), fakeOps, restoreLogs.Add);
        AssertTrue(restoreRes.AllSucceeded, $"Write-ahead restore failed when nothing written yet: {string.Join(" | ", restoreRes.Notes)}");

        // Also test Fixed fan write-ahead pause hook when GPU lock is not needed (Performance + Fixed 160)
        var fanAdapter = new FakeReconcilerAdapter();
        string? fanTarget = null;
        int fanSyncCount = -1;
        int fanWriteCount = -1;
        WatchdogOwnershipSnapshot? fanSnapshot = null;

        using var fanRec = new HardwareReconciler(
            fanAdapter,
            UniqueTestMutex(),
            beforeFirstHardwareWriteHook: target =>
            {
                if (fanTarget != null) return;
                fanTarget = target;
                fanSyncCount = fanAdapter.WatchdogSyncs.Count;
                fanWriteCount = fanAdapter.SetFixedFanDuties.Count;
                fanSnapshot = fanAdapter.WatchdogSyncs.Count > 0 ? fanAdapter.WatchdogSyncs[^1] : null;
            });

        var perfFixed = AppSettingsV2.CreateDefault() with
        {
            SelectedPowerProfile = PowerProfileId.Performance,
            SelectedFanProfile = FanProfileMode.Fixed,
            FixedFanDuty = 160
        };
        var perfFs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Fixed, 160);
        HardwareDesiredState perfDesired = HardwareDesiredStateResolver.Resolve(
            perfFixed, true, perfFs, normEv, governorActionsArmed: false, managePowerPlan: false, externalTurboPreExisting: false, activeLadderFixedDuty: null);

        fanRec.Reconcile(perfDesired, new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 }, true, perfFixed.BasePlanName, true, false, DateTime.UtcNow, normEv);

        AssertEqual("SetFixedFans", fanTarget, "Expected pause hook on SetFixedFans before first EC fan write");
        AssertTrue(fanSyncCount >= 1, "Write-ahead watchdog sync must occur BEFORE SetFixedFans pause hook");
        AssertEqual(0, fanWriteCount, "SetFixedFans must NOT have been called when pause hook fired");
        AssertTrue(fanSnapshot != null && fanSnapshot.FixedFanOverrideOwned, "Write-ahead snapshot must mark FixedFanOverrideOwned=true");
    }

    private static void Hardening_ManagedPlanBothSourcesAndWatchdogNormalCapsRestoreBeforeOriginalPlan()
    {
        var adapter = new FakeReconcilerAdapter();
        var fakeWd = new FakeWatchdogController();
        string tmpDir = Path.Combine(Path.GetTempPath(), $"aorus-harden-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        string statePath = Path.Combine(tmpDir, "wd-state.json");
        string hbPath = Path.Combine(tmpDir, "wd-hb.txt");

        try
        {
            using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
            var wd = new WatchdogSupervisor(fakeWd, statePath, hbPath, "mock-wd.exe", Environment.ProcessId, DateTime.UtcNow, timeoutMs: 10000);
            var settings = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Performance, SelectedFanProfile = FanProfileMode.Normal };
            using var coord = new AppCoordinator(settings, rec, wd, statePath);
            coord.ManagePowerPlan = true;
            coord.OriginalPowerPlanGuid = adapter.OriginalGuid.ToString();
            rec.ManagedPlanGuid = adapter.ManagedGuid;
            rec.OriginalPlanGuid = adapter.OriginalGuid;

            // 1. ApplyProfileCpuCaps(bothSources: true) writes BOTH AC and DC profile caps
            DateTime t0 = DateTime.UtcNow;
            ReconcileResult bothRes = coord.ApplyProfileCpuCaps(onAc: true, t0, bothSources: true);
            AssertTrue(string.IsNullOrEmpty(bothRes.CpuCapWarning), $"Unexpected warning: {bothRes.CpuCapWarning}");
            AssertEqual(1, adapter.RestoredBothCaps.Count, "Expected ApplyProfileBothSources to be called once");
            AssertEqual(new CpuFreqCapProfile(2800, 3600), adapter.RestoredBothCaps[0].Ac);
            AssertEqual(new CpuFreqCapProfile(2200, 2800), adapter.RestoredBothCaps[0].Dc);

            // 2. During Clamp(Hard), Desired.Normal stays unclamped (2800/3600 & 2200/2800) while Effective is 2000/2400,
            //    and watchdog state receives unclamped NormalAcCaps/NormalDcCaps + CpuClampActive=true + ManagedPlanGuid.
            var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
            var hardEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard };
            HardwareDesiredState hardDesired = HardwareDesiredStateResolver.Resolve(
                settings, onAc: true, fs, hardEv, governorActionsArmed: true, managePowerPlan: true, externalTurboPreExisting: false);
            AssertEqual(new CpuFreqCapProfile(2000, 2400), hardDesired.EffectiveAcCpuCaps);
            AssertEqual(new CpuFreqCapProfile(2000, 2400), hardDesired.EffectiveDcCpuCaps);
            AssertEqual(new CpuFreqCapProfile(2800, 3600), hardDesired.NormalAcCpuCaps);
            AssertEqual(new CpuFreqCapProfile(2200, 2800), hardDesired.NormalDcCpuCaps);

            rec.Reconcile(hardDesired, new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 }, true, settings.BasePlanName, true, false, t0.AddSeconds(2), hardEv);
            WatchdogOwnershipSnapshot clampSync = adapter.WatchdogSyncs.Last(s => s.CpuClampActive);
            AssertEqual(adapter.ManagedGuid.ToString(), clampSync.ManagedPlanGuid);
            AssertEqual(new CpuFreqCapProfile(2800, 3600), clampSync.NormalAcCaps);
            AssertEqual(new CpuFreqCapProfile(2200, 2800), clampSync.NormalDcCaps);

            // 3. HardwareFailsafeRestorer restores NormalAcCaps/NormalDcCaps on ManagedPlanGuid STRICTLY BEFORE RestorePowerPlan when CpuClampActive=true
            var ops = new FakeFailsafeHardwareOps();
            var logs = new List<string>();
            var activeClampState = new WatchdogState
            {
                CpuClampActive = true,
                ManagedPlanGuid = adapter.ManagedGuid.ToString(),
                OriginalPowerPlanGuid = adapter.OriginalGuid.ToString(),
                NormalAcCaps = new CpuFreqCapProfile(2800, 3600),
                NormalDcCaps = new CpuFreqCapProfile(2200, 2800)
            };
            FailsafeRestoreResult r1 = HardwareFailsafeRestorer.Restore(activeClampState, statePath, ops, logs.Add);
            AssertTrue(r1.AllSucceeded, $"Expected AllSucceeded=true: {string.Join(" | ", r1.Notes)}");
            int idxManaged = ops.Calls.FindIndex(c => c.StartsWith($"RestoreManagedPlanCaps({adapter.ManagedGuid}, AC=2800/3600, DC=2200/2800)", StringComparison.Ordinal));
            int idxOrig = ops.Calls.IndexOf("RestorePowerPlan");
            AssertTrue(idxManaged >= 0, $"Expected RestoreManagedPlanCaps call; got: {string.Join(", ", ops.Calls)}");
            AssertTrue(idxOrig > idxManaged, $"RestoreManagedPlanCaps ({idxManaged}) must precede RestorePowerPlan ({idxOrig})");

            // 4. Skips RestoreManagedPlanCaps when CpuClampActive == false
            var ops2 = new FakeFailsafeHardwareOps();
            var inactiveState = activeClampState with { CpuClampActive = false };
            FailsafeRestoreResult r2 = HardwareFailsafeRestorer.Restore(inactiveState, statePath, ops2, logs.Add);
            AssertTrue(r2.AllSucceeded, $"Expected AllSucceeded=true when CpuClampActive=false: {string.Join(" | ", r2.Notes)}");
            AssertTrue(!ops2.Calls.Any(c => c.StartsWith("RestoreManagedPlanCaps", StringComparison.Ordinal)),
                "Must skip RestoreManagedPlanCaps when CpuClampActive=false");
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { /* ignore */ }
        }
    }

    private static void HardwareReconciler_RejectsCpuClampWhenManagedPlanNotActiveAndReclaims()
    {
        var adapter = new FakeReconcilerAdapter
        {
            ActivePlanGuid = Guid.Parse("99999999-9999-9999-9999-999999999999"),
            AllowAutoReclaim = false
        };
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault();
        var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var clampEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, StateChanged = true };
        var ecNormal = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 };
        DateTime t0 = new(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
        HardwareDesiredState desired = HardwareDesiredStateResolver.Resolve(settings, true, fs, clampEv, true, true, false);

        ReconcileResult failed = rec.Reconcile(desired, ecNormal, true, settings.BasePlanName, autoReclaimExternalPlan: false, false, t0, clampEv);
        AssertEqual(false, rec.CpuClampApplied, "CpuClampApplied must remain false when managed plan cannot be activated");
        AssertTrue(!string.IsNullOrEmpty(failed.CpuCapWarning), "Expected CpuCapWarning when managed plan not active");

        adapter.AllowAutoReclaim = true;
        ReconcileResult ok = rec.Reconcile(desired, ecNormal with { FixedFanStatus = 1, FixedFanSpeed = 229 }, true, settings.BasePlanName, autoReclaimExternalPlan: true, false, t0.AddSeconds(3), clampEv);
        AssertEqual(true, rec.CpuClampApplied, "CpuClampApplied must become true once managed plan is reclaimed");
        AssertEqual<string?>(null, ok.CpuCapWarning, "Expected CpuCapWarning cleared after reclaim");
        AssertEqual(adapter.ManagedGuid, adapter.ActivePlanGuid);
    }

    private static void AppCoordinator_MidWarningExternalTurboDropClaimsOwnershipAndApplies229()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-turbodrop-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string statePath = Path.Combine(dir, "wd-state.json");
            string hbPath = Path.Combine(dir, "wd-hb.txt");
            var fakeWd = new FakeWatchdogController();
            var adapter = new FakeReconcilerAdapter();
            var t0 = new DateTime(2026, 12, 21, 0, 10, 0, DateTimeKind.Utc);
            var wd = new WatchdogSupervisor(fakeWd, statePath, hbPath, "mock-wd.exe", Environment.ProcessId, t0, timeoutMs: 10000);
            using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
            using var coord = new AppCoordinator(AppSettingsV2.CreateDefault(), rec, wd, statePath);

            var ecTurbo = new EcTelemetry { IsAvailable = true, CpuTempC = 89, GpuTempC = 72, FixedFanStatus = 1, FixedFanSpeed = 229 };
            var gpuLoad = new GpuTelemetry { IsAvailable = true, TempC = 72, PowerWatts = 80.0 };

            AssertTrue(coord.ArmGovernor(adapter.ManagedGuid, adapter.OriginalGuid, ecTurbo, t0, out string? armErr), $"Arm failed: {armErr}");
            coord.Tick(t0.AddSeconds(1), ecTurbo, gpuLoad, null, ecTurbo, gpuLoad, null, true, true, false);
            coord.Tick(t0.AddSeconds(2), ecTurbo, gpuLoad, null, ecTurbo, gpuLoad, null, true, true, false);
            AssertEqual(GovernorState.Warning, coord.Governor.State);
            AssertEqual(true, coord.Reconciler.PreservedExternalTurbo, "Pre-existing Turbo 229 should be preserved");
            AssertEqual(false, coord.Reconciler.FixedFanOverrideOwned, "Must not claim fan ownership while Turbo 229 is active");
            AssertEqual(0, adapter.SetFixedFanDuties.Count, "Must not overwrite active external Turbo 229");

            // Drop external Turbo mid-Warning -> must immediately clear preservation, claim ownership, and write FixedFans(229)
            var ecDropped = ecTurbo with { FixedFanStatus = 0, FixedFanSpeed = 0 };
            coord.Tick(t0.AddSeconds(4), ecDropped, gpuLoad, null, ecTurbo, gpuLoad, null, true, true, false);
            AssertEqual(GovernorState.Warning, coord.Governor.State);
            AssertEqual(false, coord.Reconciler.PreservedExternalTurbo, "PreservedExternalTurbo must clear when GCC drops Turbo mid-Warning");
            AssertEqual(true, coord.Reconciler.FixedFanOverrideOwned, "Must claim fan ownership after Turbo drops mid-Warning");
            AssertEqual(1, adapter.SetFixedFanDuties.Count, "Expected exactly one SetFixedFans(229) write after Turbo drop");
            AssertEqual(229, adapter.SetFixedFanDuties[0]);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void HardwareReconciler_UnverifiedWriteStillClaimsOwnershipAndAvoidsRetrySpam()
    {
        var adapter = new FakeReconcilerAdapter { SimulateUnverifiedWrites = true };
        using var rec = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = AppSettingsV2.CreateDefault();
        var fs = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var clampEv = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, StateChanged = true };
        var ecNormal = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0 };
        DateTime t0 = new(2026, 12, 21, 0, 20, 0, DateTimeKind.Utc);
        HardwareDesiredState desired = HardwareDesiredStateResolver.Resolve(settings, true, fs, clampEv, true, true, false);

        rec.Reconcile(desired, ecNormal, true, settings.BasePlanName, true, false, t0, clampEv);
        AssertEqual(true, rec.FixedFanOverrideOwned, "Unverified fan write must still claim ownership");
        AssertEqual(false, rec.FixedFanVerified, "Unverified fan write must record FixedFanVerified=false");
        AssertEqual(true, rec.GpuLockApplied, "Unverified GPU lock must still claim ownership");
        AssertEqual(false, rec.GpuLockVerified, "Unverified GPU lock must record GpuLockVerified=false");
        AssertEqual(1, adapter.SetFixedFanDuties.Count);
        AssertEqual(1, adapter.LockedGpu.Count);

        // Reconcile 1s later MUST NOT spam retries
        rec.Reconcile(desired, ecNormal, true, settings.BasePlanName, true, false, t0.AddSeconds(1), clampEv);
        AssertEqual(1, adapter.SetFixedFanDuties.Count, "Retry cooldown must prevent SetFixedFans spam");
        AssertEqual(1, adapter.LockedGpu.Count, "Retry cooldown must prevent LockGpuClocks spam");
    }

    private static void HwinfoAndCsv_LogsGpuMemoryJunctionWithoutTriggeringThermalGuardCutoff()
    {
        var readings = new List<HwinfoRawReading>
        {
            new(1, "GPU Hot Spot Temperature", "°C", 85.8, "dGPU [#1]: NVIDIA GeForce RTX 4070 Laptop"),
            new(1, "GPU Memory Junction Temperature", "°C", 86.0, "dGPU [#1]: NVIDIA GeForce RTX 4070 Laptop")
        };

        HwinfoTelemetry hw = HwinfoSharedMemoryReader.MatchReadings(readings);
        AssertEqual(true, hw.IsAvailable);
        AssertEqual(85.8, hw.GpuHotspotTempC);
        AssertEqual(86.0, hw.GpuMemoryJunctionTempC);

        // CSV logger writes hwinfo_gpu_mem_junc_c column and value
        string tmpCsv = Path.Combine(Path.GetTempPath(), $"aorus-memjunc-{Guid.NewGuid():N}.csv");
        try
        {
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tmpCsv);
                logger.Write(new TelemetrySnapshot
                {
                    TimestampUtc = DateTime.UtcNow,
                    TimestampLocal = DateTime.Now,
                    Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 65, GpuTempC = 60 },
                    Gpu = new GpuTelemetry { IsAvailable = true, TempC = 60, PowerWatts = 80.0 },
                    Hwinfo = hw
                });
            }

            string[] lines = File.ReadAllLines(tmpCsv);
            AssertTrue(lines.Length >= 2, "Expected header and 1 data row");
            string[] headers = lines[0].Split(',');
            string[] values = lines[1].Split(',');
            int idx = Array.IndexOf(headers, "hwinfo_gpu_mem_junc_c");
            AssertTrue(idx >= 0, "CSV header must contain hwinfo_gpu_mem_junc_c");
            AssertEqual("86.0", values[idx], "CSV row must log GpuMemoryJunctionTempC as 86.0");
        }
        finally
        {
            if (File.Exists(tmpCsv)) File.Delete(tmpCsv);
        }

        // ThermalGuard cutoff logic MUST NOT trigger on GPU Memory Junction temp alone
        var guard = new ThermalGuard { CpuCutoffC = 88, GpuCutoffC = 85, GpuHotspotCutoffC = 98, ConsecutiveSamplesRequired = 1 };
        var ecSafe = new EcTelemetry { IsAvailable = true, CpuTempC = 65, GpuTempC = 70 };
        var gpuSafe = new GpuTelemetry { IsAvailable = true, TempC = 68 };
        var hwHotMem = new HwinfoTelemetry { IsAvailable = true, CpuPackageTempC = 65, GpuHotspotTempC = 80.0, GpuMemoryJunctionTempC = 105.0 };
        var (state, msg) = guard.Evaluate(ecSafe, gpuSafe, hwHotMem);
        AssertEqual(GuardState.Ok, state, $"MemJunc must not trigger ThermalGuard cutoff (got {state}: {msg})");
    }

    private static string? FindRepoFile(string relativePath)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        return null;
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

    private static void ProfileSafetyMatrixMapper_MatchesProfileSafetyFloorAndDynamicTrackerForEveryCell()
    {
        int[] testDuties = [60, 120, 160, 229];
        var t0 = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

        foreach (bool dynamicActive in new[] { false, true })
        {
            var tracker = new DynamicThermalFloorTracker();
            if (dynamicActive)
            {
                var hotEc = new EcTelemetry { IsAvailable = true, CpuTempC = 82, GpuTempC = 76 };
                var hotGpu = new GpuTelemetry { IsAvailable = true, TempC = 76 };
                for (int s = 0; s <= 6; s++)
                    _ = tracker.Evaluate(t0.AddSeconds(s), hotEc, hotGpu, null, PowerProfileId.Cool, FanProfileMode.Quiet, 100);
                AssertTrue(tracker.IsActive, "DynamicThermalFloorTracker should be active after 6 s sustained heat");
            }

            foreach (int duty in testDuties)
            {
                ProfileSafetyMatrixSnapshot matrix = ProfileSafetyMatrixMapper.Build(
                    tracker, duty, PowerProfileId.Cool, FanProfileMode.Fixed);
                AssertEqual(20, matrix.Cells.Count, "Matrix must contain 4x5 = 20 cells");
                AssertEqual(dynamicActive, matrix.DynamicFloorActive, "DynamicFloorActive mismatch");

                foreach (ProfileSafetyMatrixCell cell in matrix.Cells)
                {
                    FanSafetyResolution expected = tracker.ResolveWithCurrentState(cell.PowerProfile, cell.FanMode, duty);
                    AssertEqual(expected.EffectiveMode, cell.EffectiveMode, $"{cell.PowerProfile}x{cell.FanMode}@{duty} EffectiveMode");
                    AssertEqual(expected.EffectiveFixedDuty, cell.EffectiveDuty, $"{cell.PowerProfile}x{cell.FanMode}@{duty} EffectiveDuty");
                    AssertEqual(expected.StaticFloorApplied, cell.IsStaticFloorApplied, $"{cell.PowerProfile}x{cell.FanMode}@{duty} StaticFloorApplied");
                    AssertEqual(expected.DynamicFloorApplied, cell.IsDynamicFloorApplied, $"{cell.PowerProfile}x{cell.FanMode}@{duty} DynamicFloorApplied");

                    bool expectedBlocked = cell.FanMode == FanProfileMode.Quiet && !ProfileSafetyFloor.GetRule(cell.PowerProfile).AllowQuiet;
                    AssertEqual(expectedBlocked, cell.IsBlocked, $"{cell.PowerProfile}x{cell.FanMode}@{duty} IsBlocked");
                }
            }
        }
    }

    private static void ProfileReadbackVerifier_FlagsFanGpuDynBoostAndCpuCapMismatches()
    {
        var adapter = new FakeReconcilerAdapter();
        using var reconciler = new HardwareReconciler(adapter, UniqueTestMutex());
        var settings = (AppSettingsV2.CreateDefault() with
        {
            SelectedPowerProfile = PowerProfileId.Performance,
            SelectedFanProfile = FanProfileMode.Fixed,
            FixedFanDuty = 180,
            PerformanceDisableDynamicBoost = true
        }).Sanitize();

        var desired = HardwareDesiredStateResolver.Resolve(
            settings, onAc: true,
            ProfileSafetyFloor.ResolveStatic(settings.SelectedPowerProfile, settings.SelectedFanProfile, settings.FixedFanDuty),
            null, governorActionsArmed: false, managePowerPlan: true, externalTurboPreExisting: false);

        var matchingSnap = new TelemetrySnapshot
        {
            Ec = new EcTelemetry { IsAvailable = true, FixedFanStatus = 1, FixedFanSpeed = 180, AutoFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = 1 },
            Gpu = new GpuTelemetry { IsAvailable = true },
            Power = new PowerPlanTelemetry { OnAcPower = true, EcoreMaxFreqMHz = 2800, PcoreMaxFreqMHz = 3600 }
        };

        ProfileReadbackReport okReport = ProfileReadbackVerifier.Verify(settings, desired, matchingSnap, reconciler, managingPlan: true);
        AssertTrue(!okReport.HasAnyMismatch, "Matching EC/DynBoost(inverted=1)/CPU read-back must not flag mismatch");

        // Now mismatch fan duty, inverted DynBoost getter (0 instead of 1), and CPU cap
        var mismatchSnap = new TelemetrySnapshot
        {
            Ec = new EcTelemetry { IsAvailable = true, FixedFanStatus = 0, FixedFanSpeed = 0, AutoFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = 0 },
            Gpu = new GpuTelemetry { IsAvailable = true },
            Power = new PowerPlanTelemetry { OnAcPower = true, EcoreMaxFreqMHz = 2000, PcoreMaxFreqMHz = 2400 }
        };

        ProfileReadbackReport badReport = ProfileReadbackVerifier.Verify(settings, desired, mismatchSnap, reconciler, managingPlan: true);
        AssertTrue(badReport.HasAnyMismatch, "Mismatched read-back must flag HasAnyMismatch");
        AssertTrue(!badReport.Items[0].IsMatch, "Fan mismatch must be flagged");
        AssertTrue(!badReport.Items[2].IsMatch, "Inverted DynamicBoost getter mismatch must be flagged");
        AssertTrue(!badReport.Items[3].IsMatch, "CPU cap mismatch must be flagged");
    }

    private static void AppCoordinator_ReleaseAllOverridesRestoresBaselineAndResetsSessionProfile()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmpDir = Path.Combine(Path.GetTempPath(), $"aorus-relall-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var wd = new WatchdogSupervisor(wdCtrl, Path.Combine(tmpDir, "wd.json"), Path.Combine(tmpDir, "wd.hb"), "fake.exe", 1, DateTime.UtcNow);
            using var reconciler = new HardwareReconciler(adapter, UniqueTestMutex());
            var init = (AppSettingsV2.CreateDefault() with
            {
                SelectedPowerProfile = PowerProfileId.Balanced,
                SelectedFanProfile = FanProfileMode.Fixed,
                FixedFanDuty = 180
            }).Sanitize();
            using var coord = new AppCoordinator(init, reconciler, wd);

            var t0 = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
            var ecNorm = new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 45, FixedFanStatus = 0, AutoFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = 0 };
            var gpuNorm = new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 15 };
            _ = coord.Tick(t0, ecNorm, gpuNorm, null, ecNorm, gpuNorm, null, onAc: true, gccRunning: false, doResumeResync: false);
            AssertTrue(coord.Reconciler.FixedFanOverrideOwned, "Fixed fan override should be owned");
            AssertTrue(coord.Reconciler.GpuLockApplied, "Balanced GPU lock should be applied");
            AssertTrue(wd.IsRunning, "Watchdog should be live during active profile overrides");

            _ = coord.ReleaseAllOverrides(onAc: true, skipPlanReclaim: false, t0.AddSeconds(2));
            AssertEqual(PowerProfileId.Performance, coord.Settings.SelectedPowerProfile, "Session profile reset to Performance");
            AssertEqual(FanProfileMode.Normal, coord.Settings.SelectedFanProfile, "Session fan reset to Normal");
            AssertTrue(!coord.Settings.PerformanceDisableDynamicBoost, "DynBoost toggle reset to false");
            AssertTrue(!coord.Reconciler.HasAnyOwnedOverride, "All owned overrides must be released");
            AssertTrue(!wd.IsRunning, "Watchdog should stop cleanly after releasing all overrides");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { /* ignore */ }
        }
    }

    private static void GovernorThresholdValidator_ValidatesSetAtomicallyAndRejectsInvalidOrdering()
    {
        var okDef = GovernorThresholdValidator.TryValidateSet("80", "87", "95", "75", "80", "85");
        AssertTrue(okDef.IsValid, "Default ordered thresholds should be valid");
        AssertEqual(80, okDef.CpuStepDownC);
        AssertEqual(87, okDef.CpuWarnC);
        AssertEqual(95, okDef.CpuClampC);

        // Lowered Run B values (edit in any order -> validated together)
        var okRunB = GovernorThresholdValidator.TryValidateSet("70", "75", "80", "64", "68", "72");
        AssertTrue(okRunB.IsValid, "Lowered Run B thresholds should be valid");

        // Reject StepDown >= Warn
        var badCpuOrder = GovernorThresholdValidator.TryValidateSet("87", "87", "95", "75", "80", "85");
        AssertTrue(!badCpuOrder.IsValid && !string.IsNullOrWhiteSpace(badCpuOrder.ErrorMessage), "CPU StepDown==Warn must fail");

        // Reject Warn >= Clamp
        var badGpuOrder = GovernorThresholdValidator.TryValidateSet("80", "87", "95", "75", "86", "85");
        AssertTrue(!badGpuOrder.IsValid && !string.IsNullOrWhiteSpace(badGpuOrder.ErrorMessage), "GPU Warn>Clamp must fail");

        // Reject non-numeric & out-of-range
        AssertTrue(!GovernorThresholdValidator.TryValidateSet("abc", "87", "95", "75", "80", "85").IsValid, "Non-numeric must fail");
        AssertTrue(!GovernorThresholdValidator.TryValidateSet("40", "87", "95", "75", "80", "85").IsValid, "Out-of-range CPU must fail");
        AssertTrue(!GovernorThresholdValidator.TryValidateSet("80", "87", "95", "75", "80", "99").IsValid, "Out-of-range GPU must fail");
    }

    private static void TestSessionGuardController_OverridesNonPersistedAndRestoresBaselineOnExit()
    {
        var settings = AppSettingsV2.CreateDefault();
        var guard = new ThermalGuard
        {
            CpuWarnC = settings.ThermalGuard.CpuWarnC,
            CpuCutoffC = settings.ThermalGuard.CpuCutoffC,
            GpuWarnC = settings.ThermalGuard.GpuWarnC,
            GpuCutoffC = settings.ThermalGuard.GpuCutoffC,
            GpuHotspotCutoffC = settings.ThermalGuard.GpuHotspotCutoffC
        };

        var ctrl = new TestSessionGuardController();
        AssertTrue(!ctrl.IsActive, "Test-Session Mode must start inactive");

        ctrl.Activate(guard, settings.ThermalGuard, TestSessionAlarmPreset.Preset88_85_98);
        AssertTrue(ctrl.IsActive, "Test-Session Mode should be active");
        AssertEqual(88, guard.CpuCutoffC);
        AssertEqual(85, guard.GpuCutoffC);
        AssertEqual(98, guard.GpuHotspotCutoffC);
        AssertEqual(92, settings.ThermalGuard.CpuCutoffC, "Persisted baseline CPU cutoff must remain unchanged");

        ctrl.Activate(guard, settings.ThermalGuard, TestSessionAlarmPreset.Preset88_82_98);
        AssertEqual(82, guard.GpuCutoffC);

        ctrl.Deactivate(guard);
        AssertTrue(!ctrl.IsActive, "Test-Session Mode should expire on deactivate");
        AssertEqual(88, guard.CpuWarnC);
        AssertEqual(92, guard.CpuCutoffC);
        AssertEqual(82, guard.GpuWarnC);
        AssertEqual(85, guard.GpuCutoffC);
        AssertEqual(98, guard.GpuHotspotCutoffC);
    }

    private static void LogHygieneService_ScansAndPlansAgeAndSizeCleanupExcludingActiveAndProtectedFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-hygiene-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string oldCsv = Path.Combine(dir, "telemetry-old.csv");
            string activeCsv = Path.Combine(dir, "telemetry-active.csv");
            string oldGov = Path.Combine(dir, "governor-old.log");
            string wdState = Path.Combine(dir, "watchdog-state-app-999-abc.json");
            string marker = Path.Combine(dir, "gpu-clock-lock.marker");
            string ack = Path.Combine(dir, "last-ack-kp41.txt");

            File.WriteAllBytes(oldCsv, new byte[2 * 1024 * 1024]);
            File.WriteAllBytes(activeCsv, new byte[2 * 1024 * 1024]);
            File.WriteAllBytes(oldGov, new byte[1 * 1024 * 1024]);
            File.WriteAllText(wdState, "{}");
            File.WriteAllText(marker, "{}");
            File.WriteAllText(ack, "1");

            File.SetLastWriteTime(oldCsv, DateTime.Now.AddDays(-30));
            File.SetLastWriteTime(oldGov, DateTime.Now.AddDays(-20));
            File.SetLastWriteTime(activeCsv, DateTime.Now.AddDays(-40));
            File.SetLastWriteTime(wdState, DateTime.Now.AddDays(-60));
            File.SetLastWriteTime(marker, DateTime.Now.AddDays(-60));

            var activeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { activeCsv };

            LogFolderStats stats = LogHygieneService.ScanFolder(dir);
            AssertEqual(6, stats.TotalFileCount, "Total files scanned");
            AssertEqual(2, stats.TelemetryCsvCount, "Telemetry CSV count");
            AssertEqual(1, stats.GovLogCount, "Gov log count");
            AssertEqual(1, stats.WatchdogArtifactCount, "Watchdog artifact count");

            LogCleanupPlan agePlan = LogHygieneService.PlanCleanupByAge(dir, keepDays: 14, activeSet);
            AssertEqual(2, agePlan.Candidates.Count, "Only oldCsv and oldGov are eligible");
            AssertTrue(agePlan.Candidates.All(c => !c.FileName.Contains("active") && !c.FileName.Contains("watchdog") && !c.FileName.Contains("marker")),
                "Active/protected files must NEVER be cleanup candidates");

            LogCleanupPlan sizePlan = LogHygieneService.PlanCleanupByMaxSizeMb(dir, maxTotalMb: 3.5, activeSet);
            AssertEqual(1, sizePlan.Candidates.Count, "Oldest eligible file frees enough to hit cap");
            AssertEqual("telemetry-old.csv", sizePlan.Candidates[0].FileName);

            AssertEqual(LogDeleteMode.RecycleBin, sizePlan.DeleteMode, "Default cleanup mode must be RecycleBin");
            LogCleanupResult res = LogHygieneService.ExecuteCleanup(sizePlan, useRecycleBin: false);
            AssertEqual(1, res.DeletedCount);
            AssertEqual(0, res.FailedCount);
            AssertTrue(!File.Exists(oldCsv), "Old eligible file should be deleted");
            AssertTrue(File.Exists(activeCsv) && File.Exists(wdState) && File.Exists(marker) && File.Exists(ack),
                "Active and protected files must remain untouched");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }

    private static void CrashRecoveryInspector_InspectForensicsReportsStaleWatchdogsLastRowsAndNonAdminLimitations()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-forensics-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string csvPath = Path.Combine(dir, "telemetry-20261222-010000.csv");
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(csvPath);
                WriteSyntheticRow(logger, DateTime.Now.AddSeconds(-5), 74, 68, 0.0, "Warning", "WouldRampFans");
                WriteSyntheticRow(logger, DateTime.Now.AddSeconds(-4), 78, 72, 0.0, "Clamp", "WouldClampPower");
                logger.Stop();
            }

            string wdPath = Path.Combine(dir, "watchdog-state-app-999999-test.json");
            WatchdogProtocol.SaveState(wdPath, new WatchdogState
            {
                ParentPid = 999999,
                ParentStartTimeUtc = DateTime.UtcNow.AddMinutes(-10),
                CreatedUtc = DateTime.UtcNow.AddMinutes(-10),
                CleanExit = false,
                RecoveryCompleted = false,
                FixedFanOverrideOwned = true
            });

            ForensicsSnapshot snap = CrashRecoveryInspector.InspectForensics(dir, Environment.ProcessId, isAdmin: false, tailRows: 3);
            AssertTrue(snap.UncleanShutdownDetected, "Stale watchdog should flag unclean shutdown/forensics");
            AssertEqual(1, snap.StaleWatchdogCount, "Should find 1 stale watchdog file");
            AssertTrue(snap.LastRowSummaries.Count >= 2, "Should return last CSV row summaries");
            AssertTrue(snap.NonAdminLimitations.Count >= 3, "Non-admin limitations must be explicitly stated");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }

    private static void SessionAnalyzer_BackgroundLargeCsvFullCutoffScanDoesNotBlockCaller()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-bigcsv-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string csvPath = Path.Combine(dir, "telemetry-large.csv");
            DateTime t0 = DateTime.Now.AddSeconds(-10000);
            var sb = new System.Text.StringBuilder(1024 * 1024);
            sb.AppendLine("timestamp_local,cpu_temp_c,gpu_temp_ec_c,gpu_temp_nvml_c,gpu_power_w,fan1_rpm,fan2_rpm,on_ac,guard_state,guard_message,gov_state,gov_action");
            for (int i = 0; i < 10000; i++)
            {
                string gs = i == 7543 ? "Cutoff" : "Ok";
                string gm = i == 7543 ? "CUTOFF: GPU 86C >= 85C" : "OK";
                sb.AppendLine($"{t0.AddSeconds(i):yyyy-MM-dd HH:mm:ss},68,62,61,72.5,5100,4800,1,{gs},{gm},Normal,None");
            }
            File.WriteAllText(csvPath, sb.ToString());

            FullCsvGuardCutoffScanResult scan = Task.Run(() => SessionAnalyzer.ScanLiveCsvForGuardCutoffs(csvPath)).GetAwaiter().GetResult();
            AssertEqual(10000, scan.TotalRows, "All 10,000 rows must be scanned");
            AssertEqual(1, scan.CutoffRowCount, "Hidden cutoff row at 7543 must be found");
            AssertTrue(scan.HasCutoff, "HasCutoff must be true");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }

    private static void SessionAnalyzer_Streaming30000RowCsvMatchesExactCountsWithBoundedMemory()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-stream30k-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string csvPath = Path.Combine(dir, "telemetry-30k.csv");
            DateTime t0 = DateTime.Now.AddSeconds(-30000);
            using (var sw = new StreamWriter(csvPath, false, new System.Text.UTF8Encoding(false)))
            {
                sw.WriteLine("timestamp_local,cpu_temp_c,gpu_temp_ec_c,gpu_temp_nvml_c,gpu_power_w,fan1_rpm,fan2_rpm,on_ac,guard_state,guard_message,gov_state,gov_action,event_mark");
                for (int i = 0; i < 30000; i++)
                {
                    bool isCut = i is 12345 or 27890;
                    string gs = isCut ? "Cutoff" : "Ok";
                    string gm = isCut ? $"CUTOFF: GPU 86C >= 85C (#{i})" : "OK";
                    string mark = i is 100 or 15000 or 29900 ? $"MARK_{i}" : "";
                    int cpu = 62 + (i % 15);
                    int gpu = 58 + (i % 12);
                    sw.WriteLine($"{t0.AddSeconds(i):yyyy-MM-dd HH:mm:ss},{cpu},{gpu},{gpu - 1},74.5,5100,4800,1,{gs},{gm},Normal,None,{mark}");
                }
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long beforeBytes = GC.GetTotalMemory(true);

            SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(csvPath, replayGovernor: false);
            FullCsvGuardCutoffScanResult scan = SessionAnalyzer.ScanLiveCsvForGuardCutoffs(csvPath);

            long afterBytes = GC.GetTotalMemory(false);
            double deltaMb = (afterBytes - beforeBytes) / (1024.0 * 1024.0);

            AssertEqual(30000, rep.RowCount, "All 30,000 rows must be analyzed");
            AssertEqual(2, rep.RecordedGuardCutoffRowCount, "Both cutoff rows must be detected in single pass");
            AssertEqual(3, rep.Marks.Count, "All 3 marks must be captured");
            AssertEqual(30000, scan.TotalRows, "Streaming cutoff scan must match 30,000 rows");
            AssertEqual(2, scan.CutoffRowCount, "Streaming cutoff scan must find 2 cutoffs");
            AssertTrue(deltaMb < 40.0, $"Streaming managed memory delta should be bounded (< 40 MB), got {deltaMb:F2} MB");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }

    private static void AppCoordinator_ManagedPlanLifecycleRoutesExclusivelyThroughReconcilerAdapter()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-inc6-plan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string statePath = Path.Combine(tmp, "wd-state.json");
            string hbPath = Path.Combine(tmp, "wd-hb.txt");
            using var rec = new HardwareReconciler(adapter, mutexName: null);
            var wd = new WatchdogSupervisor(wdCtrl, statePath, hbPath, "mock-wd.exe", 1234, DateTime.UtcNow);
            using var coord = new AppCoordinator(AppSettingsV2.CreateDefault(), rec, wd, statePath);

            DateTime now = DateTime.UtcNow;
            PlanEnsureResult en = coord.EnableManagedPlan("Gaming (3.6GHz Cap)", onAc: true, now, out _);
            AssertTrue(en.Success, "EnableManagedPlan must succeed");
            AssertTrue(coord.ManagePowerPlan, "ManagePowerPlan flag must be true");
            AssertEqual(adapter.ManagedGuid, adapter.ActivePlanGuid, "Managed plan should be active");
            AssertTrue(coord.Watchdog.IsRunning, "Watchdog must be running while managing plan");

            _ = coord.ApplyRuntimeProfileCaps(new CpuFreqCapProfile(2600, 3200), new CpuFreqCapProfile(2000, 2400), onAc: true, now);
            AssertTrue(adapter.RestoredBothCaps.Count >= 2, "ApplyRuntimeProfileCaps must route AC+DC write through reconciler");

            PlanEnsureResult rc = coord.RecloneManagedPlan("Gaming (3.6GHz Cap)", onAc: true, now, out _);
            AssertTrue(rc.Success, "RecloneManagedPlan must succeed");
            AssertEqual(1, adapter.ReclonePlanCount, "Reclone must route through reconciler adapter");

            bool dis = coord.DisableManagedPlan(onAc: true, now, out _);
            AssertTrue(dis, "DisableManagedPlan must succeed");
            AssertTrue(!coord.ManagePowerPlan, "ManagePowerPlan must be false after disable");
            AssertEqual(1, adapter.RestorePlanCount, "RestoreOriginalPlan must route through reconciler adapter");
            AssertEqual(adapter.OriginalGuid, adapter.ActivePlanGuid, "Original plan must be active again");
            AssertTrue(!coord.Watchdog.IsRunning, "Watchdog should stop cleanly when no overrides remain");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void AppCoordinator_BatteryChargeLimitRoutesThroughReconcilerWithReadbackAndNoWatchdog()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-inc6-chg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string statePath = Path.Combine(tmp, "wd-state.json");
            string hbPath = Path.Combine(tmp, "wd-hb.txt");
            using var rec = new HardwareReconciler(adapter, mutexName: null);
            var wd = new WatchdogSupervisor(wdCtrl, statePath, hbPath, "mock-wd.exe", 1234, DateTime.UtcNow);
            using var coord = new AppCoordinator(AppSettingsV2.CreateDefault(), rec, wd, statePath);

            ChargeWriteResult r60 = coord.SetBatteryChargeLimit(60);
            AssertTrue(r60.Success && r60.Verified, "60% charge limit should verify read-back");
            AssertEqual(60, r60.ActualStop);
            AssertTrue(!coord.Watchdog.IsRunning, "Persistent EC charge limit must NOT start watchdog");
            AssertTrue(!coord.Reconciler.HasAnyOwnedOverride, "Charge limit must NOT claim transient watchdog override");

            ChargeWriteResult rFull = coord.SetBatteryChargeLimit(null);
            AssertTrue(rFull.Success && rFull.Verified, "Full capacity (Policy=0) should verify read-back");
            AssertEqual(GigabyteWmiWriter.ChargePolicyFull, rFull.RequestedPolicy);
            AssertEqual(2, adapter.ChargeLimitCalls.Count);

            adapter.SimulateChargeMismatch = true;
            ChargeWriteResult rMismatch = coord.SetBatteryChargeLimit(60);
            AssertTrue(rMismatch.Success && !rMismatch.Verified, "Mismatch read-back must report Verified=false");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void PowerBattery_ChargeReadbackMismatchDetectedWhenActualDiffersFromRequested()
    {
        AssertTrue(GigabyteWmiWriter.VerifyChargeReadback(4, 60, 4, 60), "Exact custom stop match");
        AssertTrue(GigabyteWmiWriter.VerifyChargeReadback(0, 100, 0, 100), "Exact full capacity match");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, 4, 80), "Stop % mismatch must fail verification");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, 0, 60), "Policy mismatch must fail verification");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(0, 100, 4, 80), "Full vs custom mismatch must fail verification");
        AssertTrue(!GigabyteWmiWriter.VerifyChargeReadback(4, 60, null, 60), "Missing policy read-back must fail verification");
    }

    private static void HardwareReconciler_ClampHardSyncsNormalCapsNotClampedCapsToWatchdog()
    {
        var adapter = new FakeReconcilerAdapter();
        using var rec = new HardwareReconciler(adapter, mutexName: null);
        var settings = AppSettingsV2.CreateDefault();
        var ec = new EcTelemetry { IsAvailable = true, CpuTempC = 96, GpuTempC = 86, FixedFanStatus = 0, AutoFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = 0 };
        var fanSafety = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Performance, FanProfileMode.Normal, 180);
        var govEval = new GovernorEvaluation { State = GovernorState.Clamp, ClampTier = GovernorClampTier.Hard, ActionSummary = "Clamp(Hard)" };
        var desired = HardwareDesiredStateResolver.Resolve(settings, true, fanSafety, govEval, true, true, false, null);

        rec.CaptureBaselinesIfNeeded(ec);
        _ = rec.Reconcile(desired, ec, onAc: true, settings.BasePlanName, autoReclaimExternalPlan: true, gccRunning: false, DateTime.UtcNow, govEval);

        AssertTrue(adapter.WatchdogSyncs.Count > 0, "Expected at least one watchdog sync during Clamp(Hard)");
        foreach (WatchdogOwnershipSnapshot snap in adapter.WatchdogSyncs)
        {
            if (snap.NormalAcCaps != null)
            {
                AssertEqual(2800, snap.NormalAcCaps.ProcFreqMaxMHz, "NormalAcCaps E-core must NEVER be overwritten with clamped 2000");
                AssertEqual(3600, snap.NormalAcCaps.ProcFreqMax1MHz, "NormalAcCaps P-core must NEVER be overwritten with clamped 2400");
            }
            if (snap.NormalDcCaps != null)
            {
                AssertEqual(2200, snap.NormalDcCaps.ProcFreqMaxMHz, "NormalDcCaps E-core must remain unclamped 2200");
                AssertEqual(2800, snap.NormalDcCaps.ProcFreqMax1MHz, "NormalDcCaps P-core must remain unclamped 2800");
            }
        }
    }

    private static void WatchdogProtocol_ResolveHeartbeatFileNameReplacesJsonWithTxt()
    {
        AssertEqual("watchdog-hb-app-1234-abc.txt", WatchdogProtocol.ResolveHeartbeatFileName("watchdog-state-app-1234-abc.json"));
        AssertEqual("watchdog-hb-1234-abc.txt", WatchdogProtocol.ResolveHeartbeatFileName("watchdog-state-1234-abc.json"));
        AssertEqual("watchdog-hb-app-1234.txt", WatchdogProtocol.ResolveHeartbeatFileName("watchdog-state-app-1234.txt"));
    }

    private static void CrashRecoveryInspector_InspectForensicsSeedsOldKp41OnFirstRun()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"aorus-kp41-seed-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            ForensicsSnapshot snap = CrashRecoveryInspector.InspectForensics(dir, Environment.ProcessId, isAdmin: false, tailRows: 3);
            AssertTrue(snap.StaleWatchdogCount == 0, "Fresh temp dir has zero stale watchdog files");
            AssertTrue(snap.NonAdminLimitations.Count >= 3, "Non-admin limitations must be populated");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }

    private static void ThermalGuardTierResolver_EnforcesTestSessionOverArmedOverUnarmedAndFaultFallback()
    {
        var s = new ThermalGuardSettings();
        var preset = new TestSessionAlarmPreset("Test 88/85/98", 84, 88, 81, 85, 98);

        // Unarmed fallback
        var unarmed = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: false, activeTestPreset: null);
        AssertEqual(ThermalGuardTier.Unarmed, unarmed.Tier);
        AssertEqual(88, unarmed.CpuWarnC);
        AssertEqual(92, unarmed.CpuCutoffC);
        AssertEqual(82, unarmed.GpuWarnC);
        AssertEqual(85, unarmed.GpuCutoffC);
        AssertEqual<int?>(98, unarmed.GpuHotspotCutoffC);
        AssertTrue(!unarmed.HotspotProvisional, "Unarmed hotspot should not be provisional");

        // Armed (user locked: advisory stays 88/82; critical moves to 97/89/100* provisional)
        var armed = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: true, activeTestPreset: null);
        AssertEqual(ThermalGuardTier.Armed, armed.Tier);
        AssertEqual(88, armed.CpuWarnC, "Armed advisory CPU must stay 88C");
        AssertEqual(97, armed.CpuCutoffC, "Armed critical CPU must be 97C");
        AssertEqual(82, armed.GpuWarnC, "Armed advisory GPU must stay 82C");
        AssertEqual(89, armed.GpuCutoffC, "Armed critical GPU must be 89C");
        AssertEqual<int?>(100, armed.GpuHotspotCutoffC, "Armed hotspot must be 100C");
        AssertTrue(armed.HotspotProvisional, "Armed hotspot must be flagged provisional");
        AssertTrue(armed.TierLabel.Contains("100°C*", StringComparison.Ordinal), $"Armed label must mark hotspot provisional: {armed.TierLabel}");

        // TestSession overrides Armed
        var test = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: true, activeTestPreset: preset);
        AssertEqual(ThermalGuardTier.TestSession, test.Tier);
        AssertEqual(88, test.CpuCutoffC);
        AssertEqual(85, test.GpuCutoffC);
        AssertEqual<int?>(98, test.GpuHotspotCutoffC);
        AssertTrue(!test.HotspotProvisional, "Test-session preset is explicit");

        // SensorFault / watchdog death fallback = armedProtectionActive: false -> Unarmed
        var faultFallback = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: false, activeTestPreset: null);
        AssertEqual(ThermalGuardTier.Unarmed, faultFallback.Tier);
        AssertEqual(92, faultFallback.CpuCutoffC);
        AssertEqual(85, faultFallback.GpuCutoffC);
    }

    private static void ThermalGuard_TierChangeResetsDebouncePreservesLatchAndKeepsQuitWordingCutoffOnly()
    {
        var s = new ThermalGuardSettings();
        var guard = new ThermalGuard { ConsecutiveSamplesRequired = 2 };
        var unarmed = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: false);
        var armed = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: true);
        var test = ThermalGuardTierResolver.Resolve(s, armedProtectionActive: true, new TestSessionAlarmPreset("Test 88/85/98", 84, 88, 81, 85, 98));

        // 1. Warning never contains QUIT GAME / STOP LOAD
        guard.ApplyEffectiveConfig(armed);
        var warn = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 90, GpuTempC = 83 }, new GpuTelemetry { IsAvailable = true, TempC = 83 });
        AssertEqual(GuardState.Warning, warn.State);
        AssertTrue(!warn.Message.Contains("QUIT GAME", StringComparison.OrdinalIgnoreCase), "Warning must NOT contain QUIT GAME wording");
        AssertTrue(!warn.Message.Contains("STOP LOAD", StringComparison.OrdinalIgnoreCase), "Warning must NOT contain STOP LOAD wording");

        // 2. One sample at Unarmed cutoff (92C), then switch tier to Armed -> counter resets (does NOT combine with next sample!)
        guard.ApplyEffectiveConfig(unarmed);
        var s1 = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 92, GpuTempC = 60 }, new GpuTelemetry { IsAvailable = true, TempC = 60 });
        AssertEqual(GuardState.Warning, s1.State); // 1/2 consecutive
        guard.ApplyEffectiveConfig(armed);
        // Switch back to unarmed; consecutive counter must have been reset by tier transition
        guard.ApplyEffectiveConfig(unarmed);
        var s2 = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 92, GpuTempC = 60 }, new GpuTelemetry { IsAvailable = true, TempC = 60 });
        AssertEqual(GuardState.Warning, s2.State, "Tier change must reset consecutive debounce counter");

        // 3. Second consecutive sample latches Cutoff with QUIT GAME / STOP LOAD
        var cut = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 92, GpuTempC = 60 }, new GpuTelemetry { IsAvailable = true, TempC = 60 });
        AssertEqual(GuardState.Cutoff, cut.State);
        AssertTrue(cut.Message.Contains("QUIT GAME / STOP LOAD NOW", StringComparison.Ordinal), "Cutoff must include QUIT GAME / STOP LOAD NOW");

        // 4. Switching tier NEVER clears _cutoffLatched automatically
        guard.ApplyEffectiveConfig(armed);
        var stillLatchedArmed = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 40 }, new GpuTelemetry { IsAvailable = true, TempC = 40 });
        AssertEqual(GuardState.Cutoff, stillLatchedArmed.State, "Tier change must never clear latched cutoff");
        AssertTrue(stillLatchedArmed.Message.Contains("[ARMED]", StringComparison.Ordinal), "Latched cutoff message tags active Armed tier");

        guard.ApplyEffectiveConfig(test);
        var stillLatchedTest = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 40 }, new GpuTelemetry { IsAvailable = true, TempC = 40 });
        AssertEqual(GuardState.Cutoff, stillLatchedTest.State, "Test-session transition must never clear latched cutoff");
        AssertTrue(stillLatchedTest.Message.Contains("[TEST-SESSION]", StringComparison.Ordinal), "Latched cutoff message tags active Test-Session tier");

        // Explicit ResetCutoff clears latch
        guard.ResetCutoff();
        var cleared = guard.Evaluate(new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 40 }, new GpuTelemetry { IsAvailable = true, TempC = 40 });
        AssertEqual(GuardState.Ok, cleared.State);
    }

    private static void CsvTelemetryLogger_AppendsGovArmedAndGuardTierTrailingColumns()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-csv-7a-{Guid.NewGuid():N}.csv");
        try
        {
            using (var logger = new CsvTelemetryLogger())
            {
                logger.Start(tmp, trackSessionMarker: false);
                logger.Write(new TelemetrySnapshot
                {
                    TimestampUtc = DateTime.UtcNow,
                    TimestampLocal = DateTime.Now,
                    Ec = new EcTelemetry { IsAvailable = true, CpuTempC = 65, GpuTempC = 58 },
                    Gpu = new GpuTelemetry { IsAvailable = true, TempC = 57, PowerWatts = 45.0 },
                    GuardState = GuardState.Ok,
                    GuardMessage = "OK",
                    GovernorArmed = true,
                    GuardTier = ThermalGuardTier.Armed.ToString()
                });
            }

            string[] lines = File.ReadAllLines(tmp);
            AssertTrue(lines.Length == 2, $"Expected header + 1 data row, got {lines.Length}");
            AssertTrue(lines[0].EndsWith(",hwinfo_gpu_mem_junc_c,gov_armed,guard_tier", StringComparison.Ordinal),
                $"Trailing CSV header mismatch: {lines[0]}");
            string[] cols = lines[1].Split(',');
            AssertEqual("1", cols[^2], "gov_armed should be 1 when GovernorArmed=true");
            AssertEqual("Armed", cols[^1], "guard_tier should be Armed");

            // Ensure SessionAnalyzer still parses the new CSV cleanly without breaking
            SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(tmp);
            AssertEqual(1, rep.RowCount);
            AssertEqual(65.0, rep.EcCpuTempC.Max);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    private static void HotkeyValidator_AndErrorDecoder_RejectUnsafeChordsAndDecode1409()
    {
        // Reject 0 modifiers
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Shift = false, Alt = false, Win = false, VirtualKey = 'M' }).IsValid, "0 modifiers rejected");
        // Reject Shift-only alphanumeric
        var shiftOnly = HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Shift = true, Alt = false, Win = false, VirtualKey = 'M' });
        AssertTrue(!shiftOnly.IsValid && (shiftOnly.ErrorMessage?.Contains("Shift-only", StringComparison.OrdinalIgnoreCase) ?? false), "Shift+M rejected");
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Shift = true, Alt = false, Win = false, VirtualKey = '5' }).IsValid, "Shift+5 rejected");
        // Reject modifier as VK
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = true, Shift = false, VirtualKey = 0x10 }).IsValid, "Shift as VK rejected");
        // Reject F12
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = true, Shift = true, VirtualKey = HotkeyValidator.VkF12 }).IsValid, "F12 rejected");
        // Reject reserved OS chords
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = true, Alt = true, Shift = false, Win = false, VirtualKey = HotkeyValidator.VkDelete }).IsValid, "Ctrl+Alt+Del rejected");
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Alt = true, Shift = false, Win = false, VirtualKey = HotkeyValidator.VkTab }).IsValid, "Alt+Tab rejected");
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Alt = true, Shift = false, Win = false, VirtualKey = HotkeyValidator.VkF4 }).IsValid, "Alt+F4 rejected");
        AssertTrue(!HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Alt = false, Shift = false, Win = true, VirtualKey = 'L' }).IsValid, "Win+L rejected");
        // Accept valid chords + Disabled bypass
        AssertTrue(HotkeyValidator.Validate(HotkeyBindingSettings.CreateDefault()).IsValid, "Ctrl+Shift+M accepted");
        AssertTrue(HotkeyValidator.Validate(new HotkeyBindingSettings { Ctrl = false, Shift = true, VirtualKey = HotkeyValidator.VkF1 + 8 }).IsValid, "Shift+F9 accepted");
        AssertTrue(HotkeyValidator.Validate(new HotkeyBindingSettings { Enabled = false, Ctrl = false, Shift = false, VirtualKey = 'M' }).IsValid, "Disabled bypasses chord rules");

        // Error decoding
        string msg1409 = Win32HotkeyErrorDecoder.FormatFailure("Ctrl+Shift+M", 1409);
        AssertTrue(msg1409.Contains("1409", StringComparison.Ordinal) && msg1409.Contains("another application", StringComparison.OrdinalIgnoreCase), "1409 names conflict cause");
        string msgOk = Win32HotkeyErrorDecoder.FormatFailure("Ctrl+Shift+M", 0);
        AssertTrue(msgOk.Contains("ACTIVE", StringComparison.Ordinal), "0 formats ACTIVE");
    }

    private static void HotkeyRegistrationManager_PingPongRollbackPreservesPreviousOn1409AndPersistsIsolated()
    {
        var registered = new Dictionary<int, (uint Mods, uint Vk)>();
        var events = new List<string>();
        uint failVk = 0;

        var mgr = new HotkeyRegistrationManager(
            (id, mods, vk) =>
            {
                events.Add($"REG:{id}:0x{vk:X2}");
                if (vk == failVk) return (false, 1409);
                registered[id] = (mods, vk);
                return (true, 0);
            },
            id =>
            {
                events.Add($"UNREG:{id}");
                registered.Remove(id);
            });

        // 1. Register default Ctrl+Shift+M on SecondaryId (first flip from PrimaryId)
        var r1 = mgr.Apply(HotkeyBindingSettings.CreateDefault());
        AssertTrue(r1.Success && r1.Registered, "Initial register succeeds");
        int firstId = mgr.ActiveHotkeyId;
        AssertEqual(1, registered.Count);

        // 2. Attempt Ctrl+Shift+K which collides (1409) -> previous hotkey MUST remain registered with zero unregister!
        failVk = 'K';
        int eventsBefore = events.Count;
        var rFail = mgr.Apply(new HotkeyBindingSettings { Ctrl = true, Shift = true, VirtualKey = 'K' });
        AssertTrue(!rFail.Success && rFail.Registered, "Previous binding stays registered on 1409");
        AssertEqual(1409, rFail.Win32Error);
        AssertEqual(firstId, mgr.ActiveHotkeyId);
        AssertEqual((uint)'M', mgr.ActiveBinding.VirtualKey);
        AssertTrue(rFail.StatusMessage.Contains("Keeping previous shortcut Ctrl+Shift+M", StringComparison.Ordinal), "Message notes rollback");
        AssertTrue(!events.Skip(eventsBefore).Any(e => e.StartsWith("UNREG:", StringComparison.Ordinal)), "Must NOT unregister old hotkey when new fails");

        // 3. Register Ctrl+Alt+F9 -> registers new ID BEFORE unregistering old ID (zero-gap ping-pong)
        failVk = 0;
        eventsBefore = events.Count;
        var r2 = mgr.Apply(new HotkeyBindingSettings { Ctrl = true, Alt = true, Shift = false, VirtualKey = HotkeyValidator.VkF1 + 8 });
        AssertTrue(r2.Success && r2.Registered, "New chord succeeds");
        AssertTrue(mgr.ActiveHotkeyId != firstId, "Ping-pong switches active ID");
        AssertEqual(1, registered.Count);
        var slice = events.Skip(eventsBefore).ToList();
        AssertTrue(slice[0].StartsWith("REG:", StringComparison.Ordinal) && slice[1].StartsWith("UNREG:", StringComparison.Ordinal),
            "Must register new chord BEFORE unregistering old chord");

        // 4. Disable unregisters active chord cleanly
        var rDis = mgr.Apply(new HotkeyBindingSettings { Enabled = false });
        AssertTrue(rDis.Success && !rDis.Registered && registered.Count == 0, "Disable unregisters cleanly");

        // 5. Disk-isolated hotkey save must NOT overwrite other fields on disk (e.g. SelectedPowerProfile)
        string tmpDir = Path.Combine(Path.GetTempPath(), $"aorus-hk-iso-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            string settingsPath = Path.Combine(tmpDir, "heimdall-settings.json");
            var disk = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Balanced, FixedFanDuty = 175 };
            AppSettingsStore.SaveV2(disk, settingsPath);

            var customHk = new HotkeyBindingSettings { Enabled = true, Ctrl = true, Alt = true, Shift = false, VirtualKey = 'J' };
            AppSettingsStore.SaveMarkEventHotkeyOnly(customHk, settingsPath);

            AppSettingsV2 reloaded = AppSettingsStore.LoadV2(settingsPath);
            AssertEqual(PowerProfileId.Balanced, reloaded.SelectedPowerProfile, "Isolated save must not clobber SelectedPowerProfile");
            AssertEqual(175, reloaded.FixedFanDuty, "Isolated save must not clobber FixedFanDuty");
            AssertEqual("Ctrl+Alt+J", reloaded.MarkEventHotkey.ChordLabel);
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { /* ignore */ }
        }
    }

    private static void TemperatureGovernor_NoHwinfoFanDutyCrossCheck_IgnoresZeroRpmSpinUpAndModeChanges()
    {
        var t0 = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

        // Case A: 0-RPM idle fan spin-up (duty 0 -> 68 while CPU steady at 50C, GPU steady at 42C) -> MUST NOT fault
        var gSpin = new TemperatureGovernor();
        for (int s = 0; s <= 35; s++)
        {
            int duty = s < 5 ? 0 : 68;
            var ev = gSpin.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 50, GpuTempC = 42, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 42, PowerWatts = 5.0 },
                onAcPower: true,
                hwinfo: null);
            AssertTrue(ev.State != GovernorState.SensorFault, $"0-RPM spin-up must NOT fault at s={s}: {ev.Reason}");
        }

        // Case B: Turbo/Whisper/AiBoost/AC flag transition resets duty baseline -> MUST NOT fault
        var gMode = new TemperatureGovernor();
        for (int s = 0; s <= 25; s++)
        {
            bool afterFlip = s >= 8;
            int duty = afterFlip ? 140 : 80;
            var ev = gMode.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 60, GpuTempC = 44, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, TurboMode = afterFlip ? 1 : 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 44, PowerWatts = 6.0 },
                onAcPower: true,
                hwinfo: null);
            AssertTrue(ev.State != GovernorState.SensorFault, $"Turbo flag toggle must NOT fault at s={s}: {ev.Reason}");
        }

        // Case C: Genuine decoupled fan ramp (duty 80 -> 130 while CPU stuck at 62C, mode stable) -> faults, then auto-recovers & resets baseline
        var gReal = new TemperatureGovernor();
        bool faulted = false;
        for (int s = 0; s <= 30; s++)
        {
            int duty = 80 + Math.Min(50, s * 2);
            var ev = gReal.Evaluate(
                t0.AddSeconds(s),
                new EcTelemetry { IsAvailable = true, CpuTempC = 62, GpuTempC = 45, CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 0 },
                new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 6.0 },
                onAcPower: true,
                hwinfo: null);
            if (ev.State == GovernorState.SensorFault) faulted = true;
        }
        AssertTrue(faulted, "Genuine decoupled fan ramp (duty 80->130) must trigger SensorFault");

        // Auto-recovery on CPU movement must clear stale duty tracking without immediately re-faulting
        var rec1 = gReal.Evaluate(
            t0.AddSeconds(31),
            new EcTelemetry { IsAvailable = true, CpuTempC = 66, GpuTempC = 45, CpuFanDutyRaw = 130, GpuFanDutyRaw = 130 },
            new GpuTelemetry { IsAvailable = true, TempC = 45, PowerWatts = 6.0 },
            onAcPower: true,
            hwinfo: null);
        AssertTrue(rec1.State != GovernorState.SensorFault, $"SensorFault should auto-recover on CPU delta: {rec1.Reason}");
    }

    private static void AppSettingsV2_SanitizePreservesProvisionalFlagsAndPopulatesStage7aDefaultsOnLegacyJson()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), $"aorus-7a-legacy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            // Minimal legacy SchemaVersion 2 JSON missing MarkEventHotkey and Armed* ThermalGuard fields
            // and with AcCpuCapsProvisional / BatteryCapsProvisional explicitly false (simulating older serialized file)
            string json = """
            {
              "SchemaVersion": 2,
              "SelectedPowerProfile": "Cool",
              "PowerProfiles": {
                "Cool": {
                  "Id": "Cool",
                  "DisplayName": "Cool",
                  "AcCpuCaps": { "ProcFreqMaxMHz": 2400, "ProcFreqMax1MHz": 3000 },
                  "BatteryCpuCaps": { "ProcFreqMaxMHz": 2000, "ProcFreqMax1MHz": 2400 },
                  "GpuMaxClockMHz": 1800,
                  "AcCpuCapsProvisional": false,
                  "BatteryCapsProvisional": false
                }
              },
              "ThermalGuard": {
                "CpuWarnC": 88,
                "CpuCutoffC": 92,
                "GpuWarnC": 82,
                "GpuCutoffC": 85,
                "GpuHotspotCutoffC": 98
              }
            }
            """;
            string path = Path.Combine(tmpDir, "heimdall-settings.json");
            File.WriteAllText(path, json);

            AppSettingsV2 loaded = AppSettingsStore.LoadV2(path);
            AssertTrue(loaded.PowerProfiles[PowerProfileId.Cool].AcCpuCapsProvisional, "Sanitize must preserve Cool AcCpuCapsProvisional=true");
            AssertTrue(loaded.PowerProfiles[PowerProfileId.Cool].BatteryCapsProvisional, "Sanitize must preserve Cool BatteryCapsProvisional=true");
            AssertEqual(88, loaded.ThermalGuard.ArmedCpuWarnC);
            AssertEqual(97, loaded.ThermalGuard.ArmedCpuCutoffC);
            AssertEqual(82, loaded.ThermalGuard.ArmedGpuWarnC);
            AssertEqual(89, loaded.ThermalGuard.ArmedGpuCutoffC);
            AssertEqual<int?>(100, loaded.ThermalGuard.ArmedGpuHotspotCutoffC);
            AssertTrue(loaded.ThermalGuard.ArmedGpuHotspotProvisional, "ArmedGpuHotspotProvisional defaults true");
            AssertEqual("Ctrl+Shift+M", loaded.MarkEventHotkey.ChordLabel);
            AssertTrue(loaded.MarkEventHotkey.Enabled, "MarkEventHotkey defaults enabled");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { /* ignore */ }
        }
    }

    private sealed class FakeSchtasksRunner : ISchtasksRunner
    {
        public List<string> Calls { get; } = [];
        public Func<string, (int, string, string)>? Handler { get; set; }
        public (int ExitCode, string StdOut, string StdErr) Run(string arguments)
        {
            Calls.Add(arguments);
            return Handler != null ? Handler(arguments) : (0, "SUCCESS", string.Empty);
        }
    }

    private sealed class FakeBootPlanRecoveryOps : IBootPlanRecoveryOps
    {
        public Guid ActiveGuid { get; set; }
        public string ActiveName { get; set; } = "Balanced";
        public Guid? ManagedGuid { get; set; }
        public Guid FallbackGuid { get; set; } = WindowsPowerController.BalancedPlanGuid;
        public CpuFreqCapProfile? AcCaps { get; set; }
        public CpuFreqCapProfile? DcCaps { get; set; }
        public List<string> Calls { get; } = [];

        public bool GetActivePlan(out Guid activeGuid, out string activeName)
        {
            activeGuid = ActiveGuid;
            activeName = ActiveName;
            return true;
        }

        public Guid? FindManagedPlanGuid(string? persistedGuid) => ManagedGuid;

        public CpuFreqCapProfile? ReadFrequencyCaps(Guid planGuid, bool onAc) => onAc ? AcCaps : DcCaps;

        public CpuCapApplyResult WriteFrequencyCapsWithoutActivating(Guid planGuid, bool onAc, CpuFreqCapProfile caps)
        {
            Calls.Add($"WRITE_NOACT:{(onAc ? "AC" : "DC")}:{caps.ProcFreqMaxMHz}/{caps.ProcFreqMax1MHz}");
            if (onAc) AcCaps = caps; else DcCaps = caps;
            return new CpuCapApplyResult(true, true, onAc, caps.ProcFreqMaxMHz, caps.ProcFreqMax1MHz, caps.ProcFreqMaxMHz, caps.ProcFreqMax1MHz, planGuid, "OK");
        }

        public Guid ResolveFallbackPlanGuid(string? basePlanName) => FallbackGuid;

        public bool RestoreActivePlan(Guid targetGuid, out string message)
        {
            Calls.Add($"RESTORE_PLAN:{targetGuid}");
            ActiveGuid = targetGuid;
            ActiveName = "Fallback";
            message = "Restored";
            return true;
        }
    }

    private static void InstallSecurityValidator_RejectsUserWritablePathsAndAcceptsAdminOnlyAcl()
    {
        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        // 1. Valid %ProgramFiles%-style rules: Admin/SYSTEM/TrustedInstaller full + Users ReadAndExecute
        var goodSec = new DirectorySecurity();
        goodSec.AddAccessRule(new FileSystemAccessRule(TestHarnessSecurity.AdminSid, FileSystemRights.FullControl, AccessControlType.Allow));
        goodSec.AddAccessRule(new FileSystemAccessRule(TestHarnessSecurity.SystemSid, FileSystemRights.FullControl, AccessControlType.Allow));
        goodSec.AddAccessRule(new FileSystemAccessRule(InstallSecurityValidator.TrustedInstallerSid, FileSystemRights.FullControl, AccessControlType.Allow));
        goodSec.AddAccessRule(new FileSystemAccessRule(usersSid, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        AssertTrue(
            InstallSecurityValidator.ValidateWriteSafeAclRules(
                InstallSecurityValidator.TrustedInstallerSid,
                goodSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "pf-dir",
                out string goodErr),
            $"Expected good ProgramFiles ACL to pass, got: {goodErr}");

        // 2. Reject non-privileged Write/Modify ACE
        var badWriteSec = new DirectorySecurity();
        badWriteSec.AddAccessRule(new FileSystemAccessRule(TestHarnessSecurity.AdminSid, FileSystemRights.FullControl, AccessControlType.Allow));
        badWriteSec.AddAccessRule(new FileSystemAccessRule(usersSid, FileSystemRights.Modify, AccessControlType.Allow));
        AssertTrue(
            !InstallSecurityValidator.ValidateWriteSafeAclRules(
                TestHarnessSecurity.AdminSid,
                badWriteSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "bad-dir",
                out string badWriteErr) && badWriteErr.Contains("write/modify", StringComparison.OrdinalIgnoreCase),
            "Users Modify ACE must be rejected");

        // 3. Reject non-privileged owner (e.g., BuiltinUsers)
        AssertTrue(
            !InstallSecurityValidator.ValidateWriteSafeAclRules(
                usersSid,
                goodSec.GetAccessRules(true, true, typeof(SecurityIdentifier)),
                "user-owned-dir",
                out string badOwnerErr) && badOwnerErr.Contains("owner", StringComparison.OrdinalIgnoreCase),
            "Non-privileged owner must be rejected");

        // 4. Reject temp/portable path when requireProgramFilesPrefix=true
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-sec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string exe = Path.Combine(tmp, "Heimdall.App.exe");
            File.WriteAllText(exe, "stub");
            File.WriteAllText(Path.Combine(tmp, "heimdall-failsafe.exe"), "stub");
            AssertTrue(
                !InstallSecurityValidator.TryValidateElevatedInstallPath(exe, requireProgramFilesPrefix: true, out string pfErr),
                "Temp folder must fail canonical ProgramFiles requirement");
            AssertTrue(pfErr.Contains("Heimdall", StringComparison.OrdinalIgnoreCase), $"Unexpected error: {pfErr}");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void AppPaths_ResolvesProgramDataStateAndSiblingOnlyWatchdogInRelease()
    {
        string tmpRoot = Path.Combine(Path.GetTempPath(), $"aorus-paths-{Guid.NewGuid():N}");
        string fakePf = Path.Combine(tmpRoot, "ProgramFiles");
        string fakePfInstall = Path.Combine(fakePf, "Heimdall");
        string fakePd = Path.Combine(tmpRoot, "ProgramData");
        string fakeRepo = Path.Combine(tmpRoot, "repo");
        string fakeAppBin = Path.Combine(fakeRepo, "src", "Heimdall.App", "bin", "Debug", "net8.0-windows");
        string fakeWdBin = Path.Combine(fakeRepo, "src", "Heimdall.Failsafe", "bin", "Debug", "net8.0-windows");
        Directory.CreateDirectory(fakePfInstall);
        Directory.CreateDirectory(fakePd);
        Directory.CreateDirectory(fakeAppBin);
        Directory.CreateDirectory(fakeWdBin);
        try
        {
            // Canonical ProgramFiles install routes state/logs to ProgramData\Heimdall\State
            AssertTrue(AppPaths.IsProgramFilesInstall(fakePfInstall, fakePf), "Must detect ProgramFiles install");
            string pfSettings = AppPaths.ResolveSettingsPath(fakePfInstall, fakePf, fakePd);
            string pfLogs = AppPaths.ResolveLogsDirectory(fakePfInstall, fakePf, fakePd);
            AssertEqual(Path.Combine(fakePd, "Heimdall", "State", "heimdall-settings.json"), pfSettings);
            AssertEqual(Path.Combine(fakePd, "Heimdall", "State", "logs"), pfLogs);

            // Portable/dev folder keeps state/logs alongside binary
            AssertTrue(!AppPaths.IsProgramFilesInstall(fakeAppBin, fakePf), "Dev bin is not ProgramFiles install");
            AssertEqual(Path.Combine(fakeAppBin, "heimdall-settings.json"), AppPaths.ResolveSettingsPath(fakeAppBin, fakePf, fakePd));
            AssertEqual(Path.Combine(fakeAppBin, "logs"), AppPaths.ResolveLogsDirectory(fakeAppBin, fakePf, fakePd));

            // Sibling-only watchdog resolution: missing sibling returns null when allowDevTreeFallback=false
            string devWd = Path.Combine(fakeWdBin, AppPaths.WatchdogExeName);
            File.WriteAllText(devWd, "wd");
            AssertEqual<string?>(null, AppPaths.ResolveWatchdogExePath(fakeAppBin, allowDevTreeFallback: false, fakePf),
                "Release mode must NEVER traverse parent dirs for watchdog");
            AssertEqual(devWd, AppPaths.ResolveWatchdogExePath(fakeAppBin, allowDevTreeFallback: true, fakePf),
                "Debug fallback finds dev-tree watchdog");

            // Once sibling exists, both modes pick sibling immediately
            string sibWd = Path.Combine(fakeAppBin, AppPaths.WatchdogExeName);
            File.WriteAllText(sibWd, "sib");
            AssertEqual(sibWd, AppPaths.ResolveWatchdogExePath(fakeAppBin, allowDevTreeFallback: false, fakePf));
        }
        finally
        {
            try { Directory.Delete(tmpRoot, true); } catch { /* ignore */ }
        }
    }

    private static void AutostartTaskService_BuildsCompliantTaskXmlAndRefusesInsecureInstallPath()
    {
        string xml = AutostartTaskService.BuildTaskXml(@"C:\Program Files\Heimdall\Heimdall.App.exe", AutostartTaskService.StartMinimizedArg, @"DESKTOP\User");
        AssertTrue(xml.Contains("<LogonType>InteractiveToken</LogonType>", StringComparison.Ordinal), "Must use InteractiveToken");
        AssertTrue(xml.Contains("<RunLevel>HighestAvailable</RunLevel>", StringComparison.Ordinal), "Must use HighestAvailable");
        AssertTrue(xml.Contains("<Delay>PT5S</Delay>", StringComparison.Ordinal), "Must delay PT5S");
        AssertTrue(xml.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>", StringComparison.Ordinal), "Must allow start on battery");
        AssertTrue(xml.Contains("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>", StringComparison.Ordinal), "Must not stop on battery");
        AssertTrue(xml.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>", StringComparison.Ordinal), "Must have unlimited ExecutionTimeLimit");
        AssertTrue(xml.Contains("<Priority>5</Priority>", StringComparison.Ordinal), "Must use Priority 5");
        AssertTrue(xml.Contains("<Arguments>--start-minimized</Arguments>", StringComparison.Ordinal), "Must pass --start-minimized");

        var runner = new FakeSchtasksRunner();
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-as-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string exe = Path.Combine(tmp, "Heimdall.App.exe");
            File.WriteAllText(exe, "stub");
            File.WriteAllText(Path.Combine(tmp, "heimdall-failsafe.exe"), "stub");

            // Refuses non-admin
            var rNonAdmin = AutostartTaskService.Register(exe, true, isAdmin: false, runner, requireProgramFilesPrefix: true);
            AssertTrue(!rNonAdmin.Success && runner.Calls.Count == 0, "Must refuse non-admin without calling schtasks");

            // Refuses portable/temp folder even as admin
            var rTemp = AutostartTaskService.Register(exe, true, isAdmin: true, runner, requireProgramFilesPrefix: true);
            AssertTrue(!rTemp.Success && runner.Calls.Count == 0, "Must refuse user-writable path without calling schtasks");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void AutostartTaskService_RegistersAndRemovesViaMockSchtasksWhenSecure()
    {
        var runner = new FakeSchtasksRunner();

        // Query when absent
        runner.Handler = _ => (1, "", "ERROR: The system cannot find the file specified.");
        var qAbsent = AutostartTaskService.QueryStatus(runner);
        AssertTrue(!qAbsent.IsInstalled, "Absent task should report IsInstalled=false");

        // Query when present with --start-minimized
        runner.Handler = _ => (0, AutostartTaskService.BuildTaskXml(@"C:\Program Files\Heimdall\Heimdall.App.exe", "--start-minimized"), "");
        var qPresent = AutostartTaskService.QueryStatus(runner);
        AssertTrue(qPresent.IsInstalled && qPresent.StartMinimized, "Present minimized task detected");

        // Unregister clean
        runner.Calls.Clear();
        runner.Handler = _ => (0, "SUCCESS: The scheduled task was deleted.", "");
        var unregOk = AutostartTaskService.Unregister(isAdmin: true, runner);
        AssertTrue(unregOk.Success && runner.Calls.Count == 1 && runner.Calls[0].Contains("/Delete", StringComparison.Ordinal), "Unregister invokes /Delete");

        // Unregister when already absent is treated as success
        runner.Handler = _ => (1, "", "ERROR: The system cannot find the file specified.");
        var unregMissing = AutostartTaskService.Unregister(isAdmin: true, runner);
        AssertTrue(unregMissing.Success, "Missing task unregister succeeds idempotently");

        // Non-admin unregister refused without calling schtasks
        runner.Calls.Clear();
        var unregNoAdmin = AutostartTaskService.Unregister(isAdmin: false, runner);
        AssertTrue(!unregNoAdmin.Success && runner.Calls.Count == 0, "Non-admin unregister refused");
    }

    private static void BootPlanRecoveryService_ScrubsStrandedClampCapsWithoutActivatingAndRestoresActiveManagedPlan()
    {
        Guid managed = Guid.NewGuid();
        Guid basePlan = Guid.NewGuid();
        var settings = AppSettingsV2.CreateDefault() with
        {
            Stage7 = new Stage7BootRecoverySettings
            {
                ManagedPlanGuid = managed.ToString(),
                LastKnownNormalAcCaps = new CpuFreqCapProfile(2800, 3600),
                LastKnownNormalDcCaps = new CpuFreqCapProfile(2200, 2800)
            }
        };

        var ops = new FakeBootPlanRecoveryOps
        {
            ManagedGuid = managed,
            ActiveGuid = managed,
            ActiveName = "Heimdall",
            FallbackGuid = basePlan,
            AcCaps = new CpuFreqCapProfile(2000, 2400), // stranded Hard clamp
            DcCaps = new CpuFreqCapProfile(1800, 2200)  // stranded lower than normal DC
        };

        BootPlanRecoveryResult res = BootPlanRecoveryService.RecoverIfNeeded(settings, isAdmin: true, ops);
        AssertTrue(res.Ran && res.RecoveredCaps && res.RestoredActivePlan && !res.HadFailure, $"Expected full recovery, got: {res.Summary}");
        AssertEqual(2800, ops.AcCaps.ProcFreqMaxMHz);
        AssertEqual(3600, ops.AcCaps.ProcFreqMax1MHz);
        AssertEqual(2200, ops.DcCaps.ProcFreqMaxMHz);
        AssertEqual(2800, ops.DcCaps.ProcFreqMax1MHz);
        AssertEqual(basePlan, ops.ActiveGuid);
        AssertTrue(ops.Calls.Contains("WRITE_NOACT:AC:2800/3600"), "Must scrub AC caps non-activating");
        AssertTrue(ops.Calls.Contains("WRITE_NOACT:DC:2200/2800"), "Must scrub DC caps non-activating");
        AssertTrue(ops.Calls.Contains($"RESTORE_PLAN:{basePlan}"), "Must restore active plan from stranded managed scheme");
    }

    private static void DeferredAutoArmController_Waits3ValidTicksTimesOutAt60sAndRespectsBootLoopBreaker()
    {
        var t0 = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);

        // 1. Waits 3 consecutive valid EC ticks (resets on invalid tick), then arms
        var c1 = new DeferredAutoArmController(enabled: true, isAdmin: true, bootLoopBreakerTripped: false, requiredValidTicks: 3, timeoutSec: 60.0);
        AssertTrue(!c1.EvaluateTick(t0, true, 52, 43, false).ShouldArmNow, "Tick 1/3");
        AssertTrue(!c1.EvaluateTick(t0.AddSeconds(1), true, 52, 43, false).ShouldArmNow, "Tick 2/3");
        AssertTrue(!c1.EvaluateTick(t0.AddSeconds(2), false, null, null, false).ShouldArmNow, "Invalid tick resets counter");
        AssertTrue(!c1.EvaluateTick(t0.AddSeconds(3), true, 53, null, true).ShouldArmNow, "Sleeping GPU counts valid (1/3)");
        AssertTrue(!c1.EvaluateTick(t0.AddSeconds(4), true, 53, null, true).ShouldArmNow, "Tick 2/3");
        var stepArm = c1.EvaluateTick(t0.AddSeconds(5), true, 53, null, true);
        AssertTrue(stepArm.ShouldArmNow && stepArm.ValidTicks == 3, "Tick 3/3 must signal ShouldArmNow");

        c1.MarkArmed(t0.AddSeconds(5));
        AssertTrue(!c1.ShouldClearBootLoopCounter(t0.AddSeconds(60), true, false, 120.0), "Not yet 120s healthy");
        AssertTrue(!c1.ShouldClearBootLoopCounter(t0.AddSeconds(130), true, true, 120.0), "Fault blocks counter clear");
        AssertTrue(c1.ShouldClearBootLoopCounter(t0.AddSeconds(130), true, false, 120.0), "Healthy >=120s clears counter");

        // 2. Times out at 60 s if sensors never stabilize
        var cTimeout = new DeferredAutoArmController(enabled: true, isAdmin: true, bootLoopBreakerTripped: false, requiredValidTicks: 3, timeoutSec: 60.0);
        AssertTrue(!cTimeout.EvaluateTick(t0, false, null, null, false).ShouldArmNow, "Start timeout clock");
        var timed = cTimeout.EvaluateTick(t0.AddSeconds(61), false, null, null, false);
        AssertEqual(DeferredAutoArmState.TimedOut, timed.State);
        AssertTrue(!timed.ShouldArmNow, "Timed-out must not arm");

        // 3. Respects boot-loop breaker
        var cBreaker = new DeferredAutoArmController(enabled: true, isAdmin: true, bootLoopBreakerTripped: true);
        AssertEqual(DeferredAutoArmState.BlockedByBootLoop, cBreaker.State);
        AssertTrue(!cBreaker.EvaluateTick(t0, true, 55, 45, false).ShouldArmNow, "Breaker blocks auto-arm");
        cBreaker.ResetBreaker();
        AssertTrue(!cBreaker.BootLoopBreakerTripped, "ResetBreaker clears breaker flag");
    }

    private static void AppSettingsV2_Stage7SettingsRoundtripAndIsolatedSavePreservesProfile()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), $"aorus-7b-s7-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            string path = Path.Combine(tmpDir, "heimdall-settings.json");
            var initial = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Cool, FixedFanDuty = 165 };
            AppSettingsStore.SaveV2(initial, path);

            AppSettingsStore.SaveStage7SettingsOnly(s => s with
            {
                AutostartEnabled = true,
                StartMinimizedToTray = true,
                AutoArmGovernorOnLaunch = true,
                ConsecutiveUncleanAutoArmBoots = -3, // should sanitize to 0
                BootLoopBreakerTripped = false,
                ManagedPlanGuid = "c0ebc41e-ebb7-43b9-b063-abc1ff879221",
                LastBootRecoverySummary = "Scrubbed test"
            }, path);

            AppSettingsV2 reloaded = AppSettingsStore.LoadV2(path);
            AssertEqual(PowerProfileId.Cool, reloaded.SelectedPowerProfile, "Isolated Stage7 save must preserve SelectedPowerProfile");
            AssertEqual(165, reloaded.FixedFanDuty, "Isolated Stage7 save must preserve FixedFanDuty");
            AssertTrue(reloaded.Stage7.AutostartEnabled, "AutostartEnabled persisted");
            AssertTrue(reloaded.Stage7.AutoArmGovernorOnLaunch, "AutoArmGovernorOnLaunch persisted");
            AssertEqual(0, reloaded.Stage7.ConsecutiveUncleanAutoArmBoots, "Negative counter sanitized to 0");
            AssertTrue(!reloaded.GovernorActionsArmed, "GovernorActionsArmed must NEVER persist true");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { /* ignore */ }
        }
    }

    private static void BootPlanRecoveryService_SkipsNonAdminAndNoOpsWhenCapsNormal()
    {
        Guid managed = Guid.NewGuid();
        var settings = AppSettingsV2.CreateDefault() with
        {
            Stage7 = new Stage7BootRecoverySettings
            {
                ManagedPlanGuid = managed.ToString(),
                LastKnownNormalAcCaps = new CpuFreqCapProfile(2800, 3600),
                LastKnownNormalDcCaps = new CpuFreqCapProfile(2200, 2800)
            }
        };

        var ops = new FakeBootPlanRecoveryOps
        {
            ManagedGuid = managed,
            ActiveGuid = WindowsPowerController.BalancedPlanGuid,
            AcCaps = new CpuFreqCapProfile(2800, 3600),
            DcCaps = new CpuFreqCapProfile(2200, 2800)
        };

        var nonAdmin = BootPlanRecoveryService.RecoverIfNeeded(settings, isAdmin: false, ops);
        AssertTrue(!nonAdmin.Ran && ops.Calls.Count == 0, "Non-admin must skip recovery cleanly");

        var clean = BootPlanRecoveryService.RecoverIfNeeded(settings, isAdmin: true, ops);
        AssertTrue(clean.Ran && !clean.RecoveredCaps && !clean.RestoredActivePlan && !clean.HadFailure && ops.Calls.Count == 0,
            "Healthy inactive managed plan must be a strict no-op with zero writes");
    }

    private static void GpuClockController_GetDefaultMarkerPath_RoutesProgramFilesToProgramDataState()
    {
        string pfInstall = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Heimdall");
        string expectedPf = Path.Combine(AppPaths.ProgramDataStateDirectory, "logs", "gpu-clock-lock.marker");
        AssertEqual(expectedPf, GpuClockController.GetDefaultMarkerPath(pfInstall),
            "ProgramFiles install must route GPU lock marker to ProgramData\\Heimdall\\State\\logs");

        string portable = Path.Combine(Path.GetTempPath(), "aorus-portable-marker-test");
        string expectedPortable = Path.Combine(portable, "logs", "gpu-clock-lock.marker");
        AssertEqual(expectedPortable, GpuClockController.GetDefaultMarkerPath(portable),
            "Portable/dev install must keep GPU lock marker under <baseDir>\\logs");
    }

    private static void HardwareCompatibilityGate_AllowsVerifiedAorus16xAsgAndFlagsBiosMismatch()
    {
        var exact = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF2"));
        AssertTrue(exact.IsVerified, "Exact AORUS 16X ASG / X6LASG / FF2 must verify");
        AssertTrue(!exact.BiosDiffersFromTested, "Exact BIOS FF2 must not flag mismatch");
        AssertEqual(HardwareCompatibilityGate.VerifiedBadgeText, exact.BadgeText);

        var caseInsensitive = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity(" gigabyte ", "aorus 16x asg", "x6lasg", "ff2"));
        AssertTrue(caseInsensitive.IsVerified, "Case-insensitive trimmed match must verify");

        var diffBios = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF5"));
        AssertTrue(!diffBios.IsVerified, "Unaccepted BIOS mismatch must LOCK writes (read-only)");
        AssertTrue(diffBios.ModelMatched && diffBios.BiosDiffersFromTested && diffBios.RequiresBiosAcceptance && !diffBios.BiosAcceptedByUser,
            "Unaccepted BIOS FF5 must report ModelMatched + RequiresBiosAcceptance");
        AssertEqual(HardwareCompatibilityGate.BiosLockedBadgeText, diffBios.BadgeText);
        AssertTrue(diffBios.StatusReason.Contains("FF5", StringComparison.Ordinal) && diffBios.StatusReason.Contains("FF2", StringComparison.Ordinal),
            "Reason must cite both detected and tested BIOS");
    }

    private static void HardwareCompatibilityGate_BlocksUnverifiedModelWrongSkuAndMissingDmi()
    {
        var otherVendor = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("LENOVO", "Legion Pro 5", "82WM", "LPCN44WW"));
        AssertTrue(!otherVendor.IsVerified, "Non-verified model must be read-only");
        AssertEqual(HardwareCompatibilityGate.UnverifiedBadgeText, otherVendor.BadgeText);
        AssertTrue(otherVendor.StatusReason.Contains("docs/PORTING.md", StringComparison.Ordinal), "Reason must point to PORTING.md");

        var otherGigabyte = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("GIGABYTE", "G5 KF", "G5KF", "FB03"));
        AssertTrue(!otherGigabyte.IsVerified, "Other Gigabyte model must be blocked");

        var wrongSku = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6OTHER", "FF2"));
        AssertTrue(!wrongSku.IsVerified, "Mismatched SKU must fail closed");

        var missing = HardwareCompatibilityGate.Evaluate(DmiSystemIdentity.Unknown);
        AssertTrue(!missing.IsVerified, "Missing DMI must fail closed");
        AssertTrue(missing.StatusReason.Contains("could not be read", StringComparison.OrdinalIgnoreCase), "Missing DMI reason must explain failure");
    }

    private static void AppCoordinator_RefusesAllEcGpuPowerAndArmWritesWhenHardwareUnverified()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-hwgate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string statePath = Path.Combine(tmp, "wd-state.json");
            string hbPath = Path.Combine(tmp, "wd-hb.txt");
            var unv = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("ASUS", "ROG Zephyrus G16", "GU605", "318"));
            using var rec = new HardwareReconciler(adapter, mutexName: null);
            var wd = new WatchdogSupervisor(wdCtrl, statePath, hbPath, "mock-wd.exe", 1234, DateTime.UtcNow);
            using var coord = new AppCoordinator(
                AppSettingsV2.CreateDefault() with { SelectedFanProfile = FanProfileMode.Fixed, FixedFanDuty = 200, SelectedPowerProfile = PowerProfileId.Cool },
                rec, wd, statePath,
                hardwareWritesAllowed: unv.IsVerified,
                hardwareCompatibility: unv);

            DateTime now = DateTime.UtcNow;
            var ec = new EcTelemetry { IsAvailable = true, CpuTempC = 85, GpuTempC = 80, FixedFanStatus = 0, FixedFanSpeed = 0 };
            var gpu = new GpuTelemetry { IsAvailable = true, TempC = 80, PowerWatts = 80.0 };

            AssertTrue(!coord.HardwareWritesAllowed, "HardwareWritesAllowed must be false");
            AssertTrue(!coord.ArmGovernor(Guid.NewGuid(), Guid.NewGuid(), ec, now, out string? armErr) && !string.IsNullOrWhiteSpace(armErr), "ArmGovernor must refuse");
            AssertTrue(!coord.EnableManagedPlan("Balanced", true, now, out _).Success, "EnableManagedPlan must refuse");
            AssertTrue(!coord.RecloneManagedPlan("Balanced", true, now, out _).Success, "RecloneManagedPlan must refuse");
            AssertTrue(!coord.SetBatteryChargeLimit(60).Success, "SetBatteryChargeLimit must refuse");
            AssertTrue(!string.IsNullOrWhiteSpace(coord.ApplyProfileCpuCaps(true, now, bothSources: true).CpuCapWarning), "ApplyProfileCpuCaps must refuse");

            CoordinatorTickResult tick = coord.Tick(now, ec, gpu, null, ec, gpu, null, true, false, false);
            AssertTrue(!coord.Watchdog.IsRunning, "Watchdog must NOT start on unverified hardware");
            AssertEqual(0, adapter.SetFixedFanDuties.Count, "Must issue ZERO fan writes");
            AssertEqual(0, adapter.ChargeLimitCalls.Count, "Must issue ZERO charge writes");
            AssertEqual(0, adapter.LockedGpu.Count, "Must issue ZERO GPU lock writes");
            AssertEqual(0, adapter.ReclonePlanCount, "Must issue ZERO power-plan reclone writes");
            AssertEqual(0, adapter.AppliedCaps.Count, "Must issue ZERO CPU cap writes");
            AssertEqual(0, adapter.CallOrder.Count, "Must issue ZERO hardware adapter calls");
            AssertEqual(0, adapter.WatchdogSyncs.Count, "Must issue ZERO watchdog ownership syncs");
            AssertTrue(tick.GovernorEval != null, "Read-only governor evaluation still runs for monitoring/logging");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void HardwareCompatibilityGate_CliWriteGuardHelperBlocksUnverifiedAndAllowsVerified()
    {
        var unv = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("MSI", "Stealth 16", "MS-15F2", "E15F2IMS.10A"));
        AssertTrue(!HardwareCompatibilityGate.TryAllowCliWrite(unv, "--set-charge-limit 60", out string refMsg), "CLI guard must block unverified");
        AssertTrue(refMsg.Contains("REFUSED", StringComparison.Ordinal) && refMsg.Contains("Stealth 16", StringComparison.Ordinal), "Refusal must name command and model");

        var ver = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF2"));
        AssertTrue(HardwareCompatibilityGate.TryAllowCliWrite(ver, "--set-charge-limit 60", out string okMsg) && string.IsNullOrEmpty(okMsg),
            "CLI guard must allow verified AORUS 16X ASG");
    }

    private static void HardwareCompatibilityGate_LocksWritesOnBiosMismatchUntilAcceptedPerVersion()
    {
        var idFf5 = new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF5");
        var locked = HardwareCompatibilityGate.Evaluate(idFf5, acceptedBiosVersion: null);
        AssertTrue(!locked.IsVerified && locked.RequiresBiosAcceptance, "FF5 without acceptance must lock writes");
        AssertEqual(HardwareCompatibilityGate.BiosLockedBadgeText, locked.BadgeText);

        var accepted = HardwareCompatibilityGate.Evaluate(idFf5, acceptedBiosVersion: "ff5");
        AssertTrue(accepted.IsVerified && accepted.BiosAcceptedByUser && !accepted.RequiresBiosAcceptance,
            "Accepting FF5 (case-insensitive) must unlock writes for FF5");
        AssertEqual(HardwareCompatibilityGate.BiosAcceptedBadgeText, accepted.BadgeText);
        AssertTrue(accepted.StatusReason.Contains("accepted", StringComparison.OrdinalIgnoreCase), "Accepted status stays visible");

        // Subsequent BIOS update to FF6 MUST re-lock writes!
        var idFf6 = new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF6");
        var relocked = HardwareCompatibilityGate.Evaluate(idFf6, acceptedBiosVersion: "FF5");
        AssertTrue(!relocked.IsVerified && relocked.RequiresBiosAcceptance && !relocked.BiosAcceptedByUser,
            "Updating BIOS FF5 -> FF6 must re-lock writes automatically");
        AssertEqual(HardwareCompatibilityGate.BiosLockedBadgeText, relocked.BadgeText);
    }

    private static void AppCoordinator_LocksOnUnacceptedBiosMismatchAndUnlocksAfterExplicitAcceptance()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmp = Path.Combine(Path.GetTempPath(), $"aorus-bioslock-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string statePath = Path.Combine(tmp, "wd-state.json");
            string hbPath = Path.Combine(tmp, "wd-hb.txt");
            string settingsPath = Path.Combine(tmp, "heimdall-settings.json");
            AppSettingsStore.SaveV2(AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Balanced }, settingsPath);

            var idFf5 = new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF5");
            var locked = HardwareCompatibilityGate.Evaluate(idFf5);
            using var rec = new HardwareReconciler(adapter, mutexName: null);
            var wd = new WatchdogSupervisor(wdCtrl, statePath, hbPath, "mock-wd.exe", 1234, DateTime.UtcNow);
            using var coord = new AppCoordinator(
                AppSettingsV2.CreateDefault(), rec, wd, statePath,
                hardwareWritesAllowed: locked.IsVerified,
                hardwareCompatibility: locked);

            DateTime now = DateTime.UtcNow;
            var ec = new EcTelemetry { IsAvailable = true, CpuTempC = 65, GpuTempC = 55 };
            AssertTrue(!coord.HardwareWritesAllowed, "Locked on unaccepted FF5");
            AssertTrue(!coord.ArmGovernor(Guid.NewGuid(), Guid.NewGuid(), ec, now, out _), "Arm refused while BIOS locked");
            AssertTrue(!coord.SetBatteryChargeLimit(60).Success, "Charge write refused while BIOS locked");

            // Explicit acceptance persisted isolated without touching SelectedPowerProfile
            AppSettingsStore.SaveStage7SettingsOnly(s => s with { AcceptedBiosVersion = "FF5" }, settingsPath);
            AppSettingsV2 reloaded = AppSettingsStore.LoadV2(settingsPath);
            AssertEqual(PowerProfileId.Balanced, reloaded.SelectedPowerProfile, "Isolated save preserves profile");
            AssertEqual("FF5", reloaded.Stage7.AcceptedBiosVersion);

            var unlocked = HardwareCompatibilityGate.Evaluate(idFf5, acceptedBiosVersion: reloaded.Stage7.AcceptedBiosVersion);
            coord.UpdateHardwareCompatibility(unlocked);
            AssertTrue(coord.HardwareWritesAllowed, "Writes unlock after explicit FF5 acceptance");
            AssertTrue(coord.SetBatteryChargeLimit(60).Success, "Charge write succeeds once FF5 accepted");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void AppSettingsV2_SetupPresetsDefaultsSanitizeAndIsolatedSave()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"heimdall-setups-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string settingsPath = Path.Combine(tmp, "heimdall-settings.json");
            AppSettingsV2 initial = AppSettingsV2.CreateDefault() with { SelectedPowerProfile = PowerProfileId.Cool };
            AssertEqual(4, initial.Setups.Count, "Default 4 built-in setups");
            AssertTrue(initial.Setups.All(s => s.IsBuiltIn), "All default setups marked built-in");
            AppSettingsStore.SaveV2(initial, settingsPath);

            // Isolated SaveSetupsOnly preserves SelectedPowerProfile & sanitizes out-of-range fields
            List<SetupPreset> saved = AppSettingsStore.SaveSetupsOnly(list =>
            {
                list.Add(new SetupPreset
                {
                    Id = "cyberpunk-log",
                    Name = "  Cyberpunk Long Recording Name Over Limit  ",
                    PowerProfile = PowerProfileId.Balanced,
                    FanProfile = FanProfileMode.Fixed,
                    FixedFanDuty = 999,
                    PerformanceDisableDynamicBoost = true, // must clear since Balanced != Performance
                    ArmGovernor = true,
                    FanReleaseLadderEnabled = false,
                    EnableCsvLogging = true,
                    EnableGovernorLogging = true,
                    IsBuiltIn = false
                });
                return list;
            }, settingsPath);

            AssertEqual(5, saved.Count);
            SetupPreset custom = saved[4];
            AssertEqual(SetupPreset.MaxNameLength, custom.Name.Length, "Name truncated to max length");
            AssertEqual(AppSettingsV2.MaxFixedFanDuty, custom.FixedFanDuty, "Fixed duty clamped to 229");
            AssertTrue(!custom.PerformanceDisableDynamicBoost, "DynBoostOff cleared on non-Performance");
            AssertTrue(custom.SummaryTag.EndsWith("·REC"), "SummaryTag reflects logging");

            AppSettingsV2 reloaded = AppSettingsStore.LoadV2(settingsPath);
            AssertEqual(PowerProfileId.Cool, reloaded.SelectedPowerProfile, "Isolated save preserves SelectedPowerProfile");
            AssertEqual(5, reloaded.Setups.Count);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void SetupPresetCatalog_FindMatchingSetupId_DetectsExactMatchAndClearsOnDrift()
    {
        List<SetupPreset> defaults = SetupPresetCatalog.CreateDefaults();

        AssertEqual("daily", SetupPresetCatalog.FindMatchingSetupId(
            defaults, PowerProfileId.Balanced, FanProfileMode.Normal, 180, false, false, true, false, false));

        // Different unused FixedFanDuty still matches Normal setup
        AssertEqual("gaming-balanced", SetupPresetCatalog.FindMatchingSetupId(
            defaults, PowerProfileId.Balanced, FanProfileMode.Normal, 200, false, true, true, false, false));

        // Drift: CSV logging toggled on -> no match
        AssertEqual(null, SetupPresetCatalog.FindMatchingSetupId(
            defaults, PowerProfileId.Balanced, FanProfileMode.Normal, 180, false, true, true, true, false));

        // Drift: Fan mode changed to Fixed -> no match
        AssertEqual(null, SetupPresetCatalog.FindMatchingSetupId(
            defaults, PowerProfileId.Performance, FanProfileMode.Fixed, 180, false, true, true, false, false));

        // Drift: Ladder disabled while armed -> no match
        AssertEqual(null, SetupPresetCatalog.FindMatchingSetupId(
            defaults, PowerProfileId.Performance, FanProfileMode.Normal, 180, false, true, false, false, false));

        // Silent matches Efficiency + Quiet + Log-Only
        AssertEqual("silent", SetupPresetCatalog.FindMatchingSetupId(
            defaults, PowerProfileId.Efficiency, FanProfileMode.Quiet, 180, false, false, true, false, false));
    }

    private static void AppCoordinator_ApplySetupBundle_AppliesAtomicallyAndRespectsSafetyFloor()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmp = Path.Combine(Path.GetTempPath(), $"heimdall-setup-coord-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            using var rec = new HardwareReconciler(adapter, mutexName: null);
            var wd = new WatchdogSupervisor(wdCtrl, Path.Combine(tmp, "wd.json"), Path.Combine(tmp, "wd.txt"), "mock-wd.exe", 1234, DateTime.UtcNow);
            using var coord = new AppCoordinator(AppSettingsV2.CreateDefault(), rec, wd, Path.Combine(tmp, "wd.json"));

            var custom = new SetupPreset
            {
                Id = "quiet-perf-test",
                Name = "Quiet Perf",
                PowerProfile = PowerProfileId.Performance,
                FanProfile = FanProfileMode.Quiet, // blocked on Performance by safety floor
                FixedFanDuty = 200,
                PerformanceDisableDynamicBoost = true,
                ArmGovernor = false,
                FanReleaseLadderEnabled = false,
                IsBuiltIn = false
            };

            AssertTrue(coord.ApplySetupBundle(custom, out string? err), $"ApplySetupBundle failed: {err}");
            AssertEqual(PowerProfileId.Performance, coord.Settings.SelectedPowerProfile);
            AssertEqual(FanProfileMode.Quiet, coord.Settings.SelectedFanProfile);
            AssertEqual(200, coord.Settings.FixedFanDuty);
            AssertTrue(coord.Settings.PerformanceDisableDynamicBoost, "DynBoostOff enabled on Performance");
            AssertTrue(!coord.Settings.FanReleaseLadder.Enabled, "Ladder disabled from setup");

            // Safety floor still blocks Quiet on Performance during Tick
            var ec = new EcTelemetry { IsAvailable = true, CpuTempC = 55, GpuTempC = 45 };
            var gpu = new GpuTelemetry { IsAvailable = true, TempC = 44 };
            CoordinatorTickResult tick = coord.Tick(DateTime.UtcNow, ec, gpu, null, ec, gpu, null, true, false, false);
            AssertEqual(FanProfileMode.Normal, tick.FanSafety.EffectiveMode, "Safety floor blocks Quiet on Performance");
            AssertTrue(tick.FanSafety.StaticFloorApplied, "Static floor applied");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void AppCoordinator_ApplySetupBundle_BlockedWhenHardwareUnverified()
    {
        var adapter = new FakeReconcilerAdapter();
        var wdCtrl = new FakeWatchdogController();
        string tmp = Path.Combine(Path.GetTempPath(), $"heimdall-setup-ro-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var unverified = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("OTHER", "UNKNOWN LAPTOP", "SKU", "1.0"));
            using var rec = new HardwareReconciler(adapter, mutexName: null);
            var wd = new WatchdogSupervisor(wdCtrl, Path.Combine(tmp, "wd.json"), Path.Combine(tmp, "wd.txt"), "mock-wd.exe", 1234, DateTime.UtcNow);
            using var coord = new AppCoordinator(
                AppSettingsV2.CreateDefault(), rec, wd, Path.Combine(tmp, "wd.json"),
                hardwareWritesAllowed: unverified.IsVerified,
                hardwareCompatibility: unverified);

            var preset = SetupPresetCatalog.CreateDefaults().First(s => s.Id == "gaming-balanced");
            AssertTrue(!coord.ApplySetupBundle(preset, out string? err), "Must refuse on unverified hardware");
            AssertTrue(!string.IsNullOrWhiteSpace(err), "Refusal reason must be non-empty");
            AssertEqual(PowerProfileId.Performance, coord.Settings.SelectedPowerProfile, "Settings unchanged on refusal");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* ignore */ }
        }
    }

    private static void HwinfoSharedMemoryReader_RejectsDeadSignatureAndStalePollTime()
    {
        const long now = 1_798_141_772;
        AssertTrue(HwinfoSharedMemoryReader.ValidateHeader(
            HwinfoSharedMemoryReader.LiveSignature, 2, 316, 100, now - 2, now, out string? okErr),
            $"Expected fresh HWiS header to pass, got: {okErr}");
        AssertTrue(HwinfoSharedMemoryReader.ValidateHeader(
            HwinfoSharedMemoryReader.LiveSignature, 2, 316, 100, now - 15, now, out _),
            "Expected 15s boundary age to pass");

        AssertTrue(!HwinfoSharedMemoryReader.ValidateHeader(
            HwinfoSharedMemoryReader.DeadSignature, 2, 316, 100, now, now, out string? deadErr),
            "Expected DEAD signature to be rejected");
        AssertTrue(deadErr != null && deadErr.Contains("DEAD", StringComparison.OrdinalIgnoreCase),
            $"Expected DEAD reason, got: {deadErr}");

        AssertTrue(!HwinfoSharedMemoryReader.ValidateHeader(
            0x12345678, 2, 316, 100, now, now, out _),
            "Expected unknown signature to be rejected");

        AssertTrue(!HwinfoSharedMemoryReader.ValidateHeader(
            HwinfoSharedMemoryReader.LiveSignature, 2, 316, 100, now - 16, now, out string? staleErr16),
            "Expected 16s stale PollTime to be rejected");
        AssertTrue(staleErr16 != null && staleErr16.Contains("stale", StringComparison.OrdinalIgnoreCase),
            $"Expected stale reason, got: {staleErr16}");

        AssertTrue(!HwinfoSharedMemoryReader.ValidateHeader(
            HwinfoSharedMemoryReader.LiveSignature, 2, 316, 100, now - 20027, now, out string? staleErrOld),
            "Expected 20027s stale PollTime to be rejected");
        AssertTrue(staleErrOld != null && staleErrOld.Contains("20027s", StringComparison.OrdinalIgnoreCase),
            $"Expected age in stale reason, got: {staleErrOld}");
    }
}
