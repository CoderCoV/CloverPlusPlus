using System;
using System.Collections.Generic;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

public static class PowerupLookupPatch
{
    private const int ArraySize = (int)PowerupScript.Identifier.count;

    private static readonly PowerupScript[] ById = new PowerupScript[ArraySize];

    private static readonly AccessTools.FieldRef<Dictionary<PowerupScript.Identifier, PowerupScript>> DictRef =
        AccessTools.StaticFieldRefAccess<Dictionary<PowerupScript.Identifier, PowerupScript>>(
            AccessTools.Field(typeof(PowerupScript), "dict_IdentifierToInstance"));

    private static readonly AccessTools.FieldRef<PowerupScript, bool> EquippedCachedRef =
        AccessTools.FieldRefAccess<PowerupScript, bool>("equippedChached");

    private static readonly AccessTools.FieldRef<PowerupScript, bool> InDrawerCachedRef =
        AccessTools.FieldRefAccess<PowerupScript, bool>("inDrawerChached");

    private static void RebuildFromDictionary()
    {
        Array.Clear(ById, 0, ById.Length);
        var dict = DictRef();
        if (dict == null)
        {
            return;
        }

        foreach (var kvp in dict)
        {
            int idx = (int)kvp.Key;
            if ((uint)idx < (uint)ById.Length)
            {
                ById[idx] = kvp.Value;
            }
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.Initialize))]
    public static class InitializeSyncPatch
    {
        [HarmonyPostfix]
        public static void Postfix(PowerupScript __instance)
        {
            if (ReferenceEquals(__instance, null))
            {
                return;
            }

            int idx = (int)__instance.identifier;
            if ((uint)idx < (uint)ById.Length && ReferenceEquals(ById[idx], null))
            {
                ById[idx] = __instance;
            }
        }
    }

    [HarmonyPatch(typeof(PowerupScript), "_Uninitialize")]
    public static class UninitializeSyncPatch
    {
        [HarmonyPostfix]
        public static void Postfix(PowerupScript __instance)
        {
            if (ReferenceEquals(__instance, null))
            {
                return;
            }

            int idx = (int)__instance.identifier;
            if ((uint)idx < (uint)ById.Length && ReferenceEquals(ById[idx], __instance))
            {
                ById[idx] = null;
            }
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.InitializeAll))]
    public static class InitializeAllSyncPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            RebuildFromDictionary();
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.GetPowerup_Quick))]
    public static class GetPowerupQuickPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(PowerupScript.Identifier identifier, ref PowerupScript __result)
        {
            int idx = (int)identifier;
            __result = (uint)idx < (uint)ById.Length ? ById[idx] : null;
            return false;
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.IsEquipped_Quick))]
    public static class IsEquippedQuickPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(PowerupScript.Identifier identifier, ref bool __result)
        {
            int idx = (int)identifier;
            PowerupScript p = (uint)idx < (uint)ById.Length ? ById[idx] : null;
            __result = !ReferenceEquals(p, null) && EquippedCachedRef(p);
            return false;
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.IsInDrawer_Quick))]
    public static class IsInDrawerQuickPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(PowerupScript.Identifier identifier, ref bool __result)
        {
            int idx = (int)identifier;
            PowerupScript p = (uint)idx < (uint)ById.Length ? ById[idx] : null;
            __result = !ReferenceEquals(p, null) && InDrawerCachedRef(p);
            return false;
        }
    }
}
