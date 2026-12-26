using System;
using System.Reflection;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

public static class EnsureDataArraysPatch
{
    [HarmonyPatch(typeof(GameplayData), "_EnsurePowerupDataArray")]
    public static class EnsurePowerupDataArrayPatch
    {
        private static readonly AccessTools.FieldRef<GameplayData, GameplayData.PowerupData[]> PowerupsDataRef =
            AccessTools.FieldRefAccess<GameplayData, GameplayData.PowerupData[]>("powerupsData");

        private static GameplayData _verifiedInstance;
        private static GameplayData.PowerupData[] _verifiedArray;

        [HarmonyPrefix]
        public static bool Prefix(GameplayData _inst)
        {
            if (_inst != null &&
                ReferenceEquals(_inst, _verifiedInstance) &&
                _verifiedArray != null &&
                ReferenceEquals(PowerupsDataRef(_inst), _verifiedArray))
            {
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(GameplayData _inst)
        {
            if (_inst != null)
            {
                GameplayData.PowerupData[] arr = PowerupsDataRef(_inst);
                if (arr != null)
                {
                    _verifiedInstance = _inst;
                    _verifiedArray = arr;
                }
            }
        }
    }

    [HarmonyPatch(typeof(GameplayData), "_EnsurePatternsArray")]
    public static class EnsurePatternsArrayPatch
    {
        private static readonly FieldInfo PatternsDataField =
            AccessTools.Field(typeof(GameplayData), "patternsData");

        private static GameplayData _verifiedInstance;
        private static object _verifiedArray;

        [HarmonyPrefix]
        public static bool Prefix(GameplayData _inst)
        {
            if (_inst != null &&
                PatternsDataField != null &&
                ReferenceEquals(_inst, _verifiedInstance) &&
                _verifiedArray != null &&
                ReferenceEquals(PatternsDataField.GetValue(_inst), _verifiedArray))
            {
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(GameplayData _inst)
        {
            if (_inst != null && PatternsDataField != null)
            {
                object arr = PatternsDataField.GetValue(_inst);
                if (arr != null)
                {
                    _verifiedInstance = _inst;
                    _verifiedArray = arr;
                }
            }
        }
    }

    [HarmonyPatch(typeof(GameplayData), "_EnsureSymbolsArray")]
    public static class EnsureSymbolsArrayPatch
    {
        private static readonly FieldInfo SymbolsDataField =
            AccessTools.Field(typeof(GameplayData), "symbolsData");

        private static GameplayData _verifiedInstance;
        private static object _verifiedArray;

        [HarmonyPrefix]
        public static bool Prefix(GameplayData _inst)
        {
            if (_inst != null &&
                SymbolsDataField != null &&
                ReferenceEquals(_inst, _verifiedInstance) &&
                _verifiedArray != null &&
                ReferenceEquals(SymbolsDataField.GetValue(_inst), _verifiedArray))
            {
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(GameplayData _inst)
        {
            if (_inst != null && SymbolsDataField != null)
            {
                object arr = SymbolsDataField.GetValue(_inst);
                if (arr != null)
                {
                    _verifiedInstance = _inst;
                    _verifiedArray = arr;
                }
            }
        }
    }
}
