using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(PlatformAPI_Steam), nameof(PlatformAPI_Steam.OwnsDlc1_UnholyFusion))]
public static class PlatformDlcCachePatch
{
    private const float RefreshIntervalSeconds = 5f;

    private static PlatformAPI_Steam _cachedInstance;
    private static bool _hasCached;
    private static bool _cachedValue;
    private static float _lastCheckRealtime = -999f;

    [HarmonyPrefix]
    public static bool Prefix(PlatformAPI_Steam __instance, ref bool __result)
    {
        if (__instance == null || !PlatformAPI.IsInitialized())
        {
            return true;
        }

        if (_hasCached &&
            ReferenceEquals(__instance, _cachedInstance) &&
            Time.realtimeSinceStartup - _lastCheckRealtime < RefreshIntervalSeconds)
        {
            __result = _cachedValue;
            return false;
        }

        return true;
    }

    [HarmonyPostfix]
    public static void Postfix(PlatformAPI_Steam __instance, bool __result)
    {
        if (__instance != null && PlatformAPI.IsInitialized())
        {
            _cachedInstance = __instance;
            _cachedValue = __result;
            _lastCheckRealtime = Time.realtimeSinceStartup;
            _hasCached = true;
        }
    }
}
