using System.Numerics;
using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

public static class SlotBetCostPatch
{
    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.GetHypotehticalMaxSpinsBuyable))]
    public static class HypoSpinsPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref int __result)
        {
            if (GameplayData.Instance == null)
            {
                __result = 0;
                return false;
            }

            BigInteger coins = GameplayData.CoinsGet();
            BigInteger singleCost = GameplayData.SpinCostGet_Single();
            if (singleCost <= 0L)
            {
                __result = GameplayData.MaxSpins_Get();
                return false;
            }

            if (coins < singleCost)
            {
                __result = 0;
                return false;
            }

            int maxSpins = GameplayData.MaxSpins_Get();
            if (maxSpins <= 0)
            {
                __result = 0;
                return false;
            }
            if (maxSpins == 1)
            {
                __result = 1;
                return false;
            }

            // Instead of dividing BigIntegers: coins / singleCost,
            // check if coins >= singleCost * maxSpins (fast multiplication)
            BigInteger maxCost = singleCost * maxSpins;
            if (coins >= maxCost)
            {
                __result = maxSpins;
                return false;
            }

            // maxSpins is small (typically <= 20). Downward linear search with multiplication
            for (int s = maxSpins - 1; s >= 2; s--)
            {
                if (coins >= singleCost * s)
                {
                    __result = s;
                    return false;
                }
            }

            __result = 1;
            return false;
        }
    }

    [HarmonyPatch(typeof(SlotMachineScript), nameof(SlotMachineScript.TopTextSet_BetCost))]
    public static class TopTextBetCostPatch
    {
        private static readonly AccessTools.FieldRef<SlotMachineScript, string> TopScreenStringRef =
            AccessTools.FieldRefAccess<SlotMachineScript, string>("topScreenString");

        private static SlotMachineScript _lastInstance;
        private static BigInteger _lastBetCost = BigInteger.MinusOne;
        private static int _lastSpins = -1;
        private static string _lastTopScreenString;

        [HarmonyPrefix]
        public static bool Prefix(SlotMachineScript __instance, bool forceUpdate)
        {
            if (forceUpdate || __instance == null || !ReferenceEquals(__instance, _lastInstance))
            {
                return true;
            }

            int spins = GameplayData.GetHypotehticalMaxSpinsBuyable();
            BigInteger betCost = GameplayData.SpinCostGet_Single() * spins;

            // Only skip formatting if spins, cost, AND the actual top-screen string object haven't been
            // overwritten by another message (e.g. spin reward or "ROUND X/Y").
            if (spins == _lastSpins &&
                betCost == _lastBetCost &&
                _lastTopScreenString != null &&
                ReferenceEquals(TopScreenStringRef(__instance), _lastTopScreenString))
            {
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(SlotMachineScript __instance)
        {
            if (__instance == null)
            {
                return;
            }

            _lastInstance = __instance;
            _lastSpins = GameplayData.GetHypotehticalMaxSpinsBuyable();
            _lastBetCost = GameplayData.SpinCostGet_Single() * _lastSpins;
            _lastTopScreenString = TopScreenStringRef(__instance);
        }
    }

    [HarmonyPatch(typeof(SlotMachineScript), "TopTextUpdate")]
    public static class TopTextUpdatePatch
    {
        private static readonly AccessTools.FieldRef<SlotMachineScript, bool> FlashWhiteRef =
            AccessTools.FieldRefAccess<SlotMachineScript, bool>("flashWhite");

        private static readonly AccessTools.FieldRef<SlotMachineScript, Color> TopColorOrangeRef =
            AccessTools.FieldRefAccess<SlotMachineScript, Color>("topTextColor_Orange");

        private static readonly AccessTools.FieldRef<SlotMachineScript, string> TopScreenStringRef =
            AccessTools.FieldRefAccess<SlotMachineScript, string>("topScreenString");

        private static readonly AccessTools.FieldRef<SlotMachineScript, int> TopScreenStringOffsetRef =
            AccessTools.FieldRefAccess<SlotMachineScript, int>("topScreenStringOffset");

        private static readonly AccessTools.FieldRef<SlotMachineScript, float> TopScreenOffsetTimerRef =
            AccessTools.FieldRefAccess<SlotMachineScript, float>("topScreenOffsetTimer");

        private static SlotMachineScript _lastInstance;
        private static string _lastSourceString;
        private static string _lastRenderedText;

        [HarmonyPrefix]
        public static bool Prefix(SlotMachineScript __instance)
        {
            if (__instance == null || __instance.ledTextTop == null)
            {
                return true;
            }

            if (FlashWhiteRef(__instance))
            {
                return true;
            }

            string src = TopScreenStringRef(__instance);
            if (src == null)
            {
                return true;
            }

            int maxChars = (Data.settings != null && Data.settings.language == Translation.Language.Japanese) ? 5 : 11;
            if (src.Length <= maxChars &&
                ReferenceEquals(__instance, _lastInstance) &&
                ReferenceEquals(src, _lastSourceString) &&
                __instance.ledTextTop.color == TopColorOrangeRef(__instance) &&
                ReferenceEquals(__instance.ledTextTop.text, _lastRenderedText))
            {
                TopScreenStringOffsetRef(__instance) = 0;
                TopScreenOffsetTimerRef(__instance) = 0f;
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(SlotMachineScript __instance)
        {
            if (__instance == null || __instance.ledTextTop == null)
            {
                return;
            }

            string src = TopScreenStringRef(__instance);
            int maxChars = (Data.settings != null && Data.settings.language == Translation.Language.Japanese) ? 5 : 11;
            if (src != null && src.Length <= maxChars)
            {
                _lastInstance = __instance;
                _lastSourceString = src;
                _lastRenderedText = __instance.ledTextTop.text;
            }
            else
            {
                _lastSourceString = null;
                _lastRenderedText = null;
            }
        }
    }
}
