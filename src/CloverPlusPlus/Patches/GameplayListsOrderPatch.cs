using System;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

public static class GameplayListsOrderPatch
{
    private static BigInteger[] _symbolValues = new BigInteger[16];
    private static float[] _symbolChances = new float[16];
    private static double[] _patternValues = new double[32];

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.SymbolsValueList_Order))]
    public static class SymbolsValueListOrderPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            List<SymbolScript.Kind> ordered = GameplayData.SymbolsValueList_Get();
            List<SymbolScript.Kind> most = GameplayData.MostValuableSymbols_GetList();
            List<SymbolScript.Kind> least = GameplayData.LeastValuableSymbols_GetList();
            List<SymbolScript.Kind> available = GameplayData.SymbolsAvailable_GetAll(sanityCheck: false);

            ordered.Clear();
            int count = available.Count;
            if (_symbolValues.Length < count)
            {
                Array.Resize(ref _symbolValues, count);
            }

            for (int i = 0; i < count; i++)
            {
                SymbolScript.Kind kind = available[i];
                ordered.Add(kind);
                _symbolValues[i] = GameplayData.Symbol_CoinsOverallValue_Get(kind);
            }

            for (int j = 0; j < count; j++)
            {
                for (int k = j + 1; k < count; k++)
                {
                    if (_symbolValues[j] < _symbolValues[k])
                    {
                        SymbolScript.Kind tmpKind = ordered[j];
                        ordered[j] = ordered[k];
                        ordered[k] = tmpKind;

                        BigInteger tmpVal = _symbolValues[j];
                        _symbolValues[j] = _symbolValues[k];
                        _symbolValues[k] = tmpVal;
                    }
                }
            }

            most.Clear();
            least.Clear();
            if (count == 0)
            {
                return false;
            }

            most.Add(ordered[0]);
            BigInteger best = _symbolValues[0];
            for (int l = 0; l < count && !(_symbolValues[l] < best); l++)
            {
                most.Add(ordered[l]);
            }

            least.Add(ordered[count - 1]);
            BigInteger worst = _symbolValues[count - 1];
            for (int m = count - 2; m >= 0 && !(_symbolValues[m] > worst); m--)
            {
                least.Add(ordered[m]);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.SymbolsChanceList_Order))]
    public static class SymbolsChanceListOrderPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            List<SymbolScript.Kind> ordered = GameplayData.SymbolsChanceList_Get();
            List<SymbolScript.Kind> most = GameplayData.MostProbableSymbols_GetList();
            List<SymbolScript.Kind> least = GameplayData.LeastProbableSymbols_GetList();
            List<SymbolScript.Kind> available = GameplayData.SymbolsAvailable_GetAll(sanityCheck: false);

            ordered.Clear();
            int count = available.Count;
            if (_symbolChances.Length < count)
            {
                Array.Resize(ref _symbolChances, count);
            }

            for (int i = 0; i < count; i++)
            {
                SymbolScript.Kind kind = available[i];
                ordered.Add(kind);
                _symbolChances[i] = GameplayData.Symbol_Chance_Get(kind, considerPowerups: true, considerScratchAndWin: false);
            }

            for (int j = 0; j < count; j++)
            {
                for (int k = j + 1; k < count; k++)
                {
                    if (_symbolChances[j] < _symbolChances[k])
                    {
                        SymbolScript.Kind tmpKind = ordered[j];
                        ordered[j] = ordered[k];
                        ordered[k] = tmpKind;

                        float tmpChance = _symbolChances[j];
                        _symbolChances[j] = _symbolChances[k];
                        _symbolChances[k] = tmpChance;
                    }
                }
            }

            most.Clear();
            least.Clear();
            if (count == 0)
            {
                return false;
            }

            most.Add(ordered[0]);
            float best = _symbolChances[0];
            for (int l = 1; l < count && !(_symbolChances[l] < best); l++)
            {
                most.Add(ordered[l]);
            }

            least.Add(ordered[count - 1]);
            float worst = _symbolChances[count - 1];
            List<SymbolScript.Kind> valuesOrdered = GameplayData.SymbolsValueList_Get();
            for (int m = count - 2; m >= 0 && !(_symbolChances[m] > worst); m--)
            {
                // Preserve vanilla index selection from _symbolsOrderedByHighestValueToLowest
                least.Add((valuesOrdered != null && m < valuesOrdered.Count) ? valuesOrdered[m] : ordered[m]);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.PatternsValueList_Order))]
    public static class PatternsValueListOrderPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            List<PatternScript.Kind> ordered = GameplayData.PatternsValueList_Get();
            List<PatternScript.Kind> most = GameplayData.MostValuablePatterns_GetList();
            List<PatternScript.Kind> least = GameplayData.LeastValuablePatterns_GetList();
            List<PatternScript.Kind> available = GameplayData.PatternsAvailable_GetAll();

            ordered.Clear();
            int count = available.Count;
            if (_patternValues.Length < count)
            {
                Array.Resize(ref _patternValues, count);
            }

            for (int i = 0; i < count; i++)
            {
                PatternScript.Kind kind = available[i];
                ordered.Add(kind);
                _patternValues[i] = GameplayData.Pattern_ValueOverall_Get(kind, includePowerups: true);
            }

            for (int j = 0; j < count; j++)
            {
                for (int k = j + 1; k < count; k++)
                {
                    if (_patternValues[j] < _patternValues[k])
                    {
                        PatternScript.Kind tmpKind = ordered[j];
                        ordered[j] = ordered[k];
                        ordered[k] = tmpKind;

                        double tmpVal = _patternValues[j];
                        _patternValues[j] = _patternValues[k];
                        _patternValues[k] = tmpVal;
                    }
                }
            }

            most.Clear();
            least.Clear();
            if (count == 0)
            {
                return false;
            }

            most.Add(ordered[0]);
            double best = _patternValues[0];
            for (int l = 0; l < count && !(_patternValues[l] < best); l++)
            {
                most.Add(ordered[l]);
            }

            least.Add(ordered[count - 1]);
            double worst = _patternValues[count - 1];
            for (int m = count - 2; m >= 0 && !(_patternValues[m] > worst); m--)
            {
                least.Add(ordered[m]);
            }

            return false;
        }
    }
}
