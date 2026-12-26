using System;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;
using UnityEngine;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(PosterScript), "FontSizePercGet_SymbolsValue")]
public static class PosterPatch
{
    [HarmonyPrefix]
    public static bool Prefix(SymbolScript.Kind symbolKind, ref float __result)
    {
        List<SymbolScript.Kind> list = GameplayData.SymbolsValueList_Get();
        if (list == null || list.Count == 0)
        {
            __result = 100f;
            return false;
        }

        BigInteger minVal = GameplayData.Symbol_CoinsOverallValue_Get(list[list.Count - 1]);
        BigInteger maxVal = GameplayData.Symbol_CoinsOverallValue_Get(list[0]);
        BigInteger diff = maxVal - minVal;
        if (diff <= 0L)
        {
            __result = 100f;
            return false;
        }

        BigInteger val = GameplayData.Symbol_CoinsOverallValue_Get(symbolKind);
        if (val <= minVal)
        {
            __result = 75f;
            return false;
        }
        if (val >= maxVal)
        {
            __result = 100f;
            return false;
        }

        BigInteger numer = val - minVal;
        float ratio = FastRatio(numer, diff);
        __result = (0.75f + 0.25f * ratio) * 100f;
        return false;
    }

    private static float FastRatio(BigInteger n, BigInteger d)
    {
        if (d <= 0L) return 0f;
        if (n >= d) return 1f;

        byte[] nBytes = n.ToByteArray();
        byte[] dBytes = d.ToByteArray();

        if (dBytes.Length <= 8)
        {
            return (float)((double)n / (double)d);
        }

        int nHigh = nBytes.Length - 1;
        while (nHigh > 0 && nBytes[nHigh] == 0) nHigh--;
        int dHigh = dBytes.Length - 1;
        while (dHigh > 0 && dBytes[dHigh] == 0) dHigh--;

        if (dHigh - nHigh > 1) return 0f;

        ulong nTop = ReadTop32(nBytes, nHigh);
        ulong dTop = ReadTop32(dBytes, dHigh);

        if (dHigh > nHigh)
        {
            dTop <<= 8;
        }

        if (dTop == 0) return 0f;
        return Mathf.Clamp01((float)nTop / (float)dTop);
    }

    [HarmonyPatch(typeof(PosterScript), "GetColorString_SymbolValue")]
    public static class SymbolColorPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(BigInteger baseValue, BigInteger currentValue, ref string __result)
        {
            if (baseValue <= 0L)
            {
                return true;
            }

            if (baseValue == currentValue)
            {
                __result = "<color=white>";
                return false;
            }
            if (currentValue < baseValue)
            {
                __result = "<color=red>";
                return false;
            }

            // Avoid dividing multi-limb BigIntegers: floor(current / base) < base * N  <=>  current < base * base * N
            BigInteger baseSq = baseValue * baseValue;
            if (currentValue < baseSq * 10)
            {
                __result = Panik.Colors.GetColorRichTextString("olive");
            }
            else if (currentValue < baseSq * 25)
            {
                __result = "<color=yellow>";
            }
            else
            {
                __result = "<color=orange>";
            }

            return false;
        }
    }

    private static ulong ReadTop32(byte[] b, int high)
    {
        ulong val = 0;
        for (int i = 0; i < 4; i++)
        {
            int idx = high - i;
            val = (val << 8) | (idx >= 0 ? b[idx] : 0UL);
        }
        return val;
    }
}
