using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(JsonUtility), nameof(JsonUtility.ToJson), typeof(object), typeof(bool))]
public static class CompactSaveJsonPatch
{
    [HarmonyPrefix]
    public static void Prefix(object obj, ref bool prettyPrint)
    {
        // Save Data.GameData without indentation/newlines to cut multi-limb byte[] JSON size by ~4-5x
        // while staying 100% compatible with vanilla JsonUtility.FromJson.
        if (obj is Data.GameData)
        {
            prettyPrint = false;
        }
    }

    [HarmonyPostfix]
    public static void Postfix(object obj, string __result)
    {
        if (obj is Data.GameData gameData && __result != null)
        {
            SaveThrottlePatch.NotifyGameDataSerialized(__result.Length, gameData.myGameDataIndex);
        }
    }
}
