using System;
using System.Numerics;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(SlotMachineScript), "_ComputePatternValue")]
public static class PatternValueOverflowPatch
{
    private static readonly BigInteger MaxDoubleBigInt = new BigInteger(double.MaxValue);

    [HarmonyPrefix]
    public static bool Prefix(PatternScript.Kind patternKind, SymbolScript.Kind symbolKind, ref BigInteger __result)
    {
        if (patternKind == PatternScript.Kind.undefined || patternKind == PatternScript.Kind.count)
        {
            return true;
        }

        if (symbolKind == SymbolScript.Kind.undefined || symbolKind == SymbolScript.Kind.count)
        {
            return true;
        }

        BigInteger allSymbolsMult = GameplayData.AllSymbolsMultiplierGet(considerPowerups: true);
        BigInteger symbolCoins = GameplayData.Symbol_CoinsOverallValue_Get(symbolKind);
        BigInteger allPatternsMult = GameplayData.AllPatternsMultiplierGet(considerPowerups: true);
        double num = GameplayData.Pattern_ValueOverall_Get(patternKind, includePowerups: true);

        // Guard against double.PositiveInfinity or numbers exceeding double.MaxValue when multiplied by 100
        BigInteger patternValueBig;
        if (double.IsInfinity(num) || double.IsNaN(num) || num >= (double.MaxValue / 100.0))
        {
            patternValueBig = MaxDoubleBigInt;
        }
        else
        {
            patternValueBig = new BigInteger(100.0 * num);
        }

        __result = allSymbolsMult * symbolCoins * allPatternsMult * patternValueBig / 100;
        return false;
    }
}
