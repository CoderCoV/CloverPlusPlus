using Cysharp.Threading.Tasks;
using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

public static class SaveThrottlePatch
{
    private const long LargeDeadlineDebtIndexThreshold = 250L;
    private const int LargeSaveJsonLengthThreshold = 250_000;
    private const float ThrottleCooldownSeconds = 20f;

    private static float _lastSaveRealtime = -999f;
    private static int _lastJsonLength;
    private static int _lastGameDataIndex = -1;

    internal static void NotifyGameDataSerialized(int jsonLength, int gameDataIndex)
    {
        _lastSaveRealtime = Time.realtimeSinceStartup;
        _lastJsonLength = jsonLength;
        _lastGameDataIndex = gameDataIndex;
    }

    private static void ResetState()
    {
        _lastSaveRealtime = -999f;
        _lastJsonLength = 0;
        _lastGameDataIndex = -1;
    }

    private static bool IsThrottledReason(Data.GameSavingReason reason)
    {
        return reason == Data.GameSavingReason.storeBuyOrReroll ||
               reason == Data.GameSavingReason.phoneReroll ||
               reason == Data.GameSavingReason.phoneSaveTime ||
               reason == Data.GameSavingReason.beginOfPlayingAtTheSlotMachine;
    }

    private static bool IsLargeSaveActive()
    {
        if (_lastJsonLength >= LargeSaveJsonLengthThreshold)
        {
            return true;
        }
        return GameplayData.Instance != null && GameplayData.DebtIndexGet() >= LargeDeadlineDebtIndexThreshold;
    }

    [HarmonyPatch(typeof(Data), nameof(Data.SaveGame))]
    public static class SaveGamePatch
    {
        [HarmonyPrefix]
        public static bool Prefix(Data.GameSavingReason reasonForSaving, int gameDataIndex, ref UniTask<bool> __result)
        {
            if (reasonForSaving == Data.GameSavingReason.newGame)
            {
                ResetState();
                return true;
            }

            if (Data.GameData.inst == null || !IsThrottledReason(reasonForSaving) || !IsLargeSaveActive())
            {
                return true;
            }

            int effectiveIndex = gameDataIndex < 0 ? Data.GameDataIndex : gameDataIndex;
            if (effectiveIndex < 0)
            {
                effectiveIndex = 0;
            }

            if (effectiveIndex == _lastGameDataIndex &&
                Time.realtimeSinceStartup - _lastSaveRealtime < ThrottleCooldownSeconds)
            {
                __result = UniTask.FromResult(true);
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Data), nameof(Data.LoadGame))]
    public static class LoadGameResetPatch
    {
        [HarmonyPrefix]
        public static void Prefix()
        {
            ResetState();
        }
    }
}
