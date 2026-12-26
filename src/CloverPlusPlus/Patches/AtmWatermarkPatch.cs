using System;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(ATMScript), nameof(ATMScript.UpdateStrings))]
public static class AtmWatermarkPatch
{
    private const string CoinSpriteEnd = "<sprite name=\"CoinSymbolOrange32\">)";
    private const string SpacedCoinSpriteEnd = " <sprite name=\"CoinSymbolOrange32\">)";

    private static string _lastInterestText;

    [HarmonyPostfix]
    public static void Postfix(ATMScript __instance)
    {
        if (__instance == null || __instance.textInterest == null)
        {
            return;
        }

        string text = __instance.textInterest.text;
        if (string.IsNullOrEmpty(text) || ReferenceEquals(text, _lastInterestText))
        {
            return;
        }

        // Subtle CloverPlusPlus watermark on the ATM interest line:
        // vanilla renders "(100<sprite>)" with no space, we render "(100 <sprite>)" like Debt/Deposited above.
        if (text.EndsWith(CoinSpriteEnd, StringComparison.Ordinal) &&
            !text.EndsWith(SpacedCoinSpriteEnd, StringComparison.Ordinal))
        {
            text = text.Substring(0, text.Length - CoinSpriteEnd.Length) + SpacedCoinSpriteEnd;
            __instance.textInterest.text = text;
        }

        _lastInterestText = text;
    }
}
