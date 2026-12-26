using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using CloverPlusPlus.Helpers;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(Strings), nameof(Strings.Sanitize))]
public static class SanitizePatch
{
    private const string SpriteCoinWhite = "<sprite name=\"CoinSymbolWhite64\">";
    private const string SpriteCoinOrange = "<sprite name=\"CoinSymbolOrange64\">";
    private const string SpriteSpin = "<sprite name=\"SpinSymbol32\">";
    private const string SpriteDice = "<sprite name=\"Dice\">";
    private const string Red666 = "<color=red>666</color>";
    private const string Yellow999 = "<color=yellow>999</color>";

    private static readonly StringBuilder FastSb = new StringBuilder(256);

    private static int _tracked666999Counter;
    private static bool _hasTempInspectedPowerup;

    [HarmonyPatch(typeof(Strings), nameof(Strings.Sanitize))]
    public static class LazyTagsTranspilerPatch
    {
        private static readonly MethodInfo SbReplaceMethod =
            AccessTools.Method(typeof(StringBuilder), nameof(StringBuilder.Replace), new[] { typeof(string), typeof(string) });

        private static bool _hasInterestMultCache;
        private static int _lastIntSign;
        private static uint[] _lastIntBits;
        private static string _cachedInt2xStr;
        private static string _cachedInt3xStr;

        private struct TagMapping
        {
            public string Tag;
            public MethodInfo Helper;
        }

        private static readonly TagMapping[] LazyTags =
        {
            new TagMapping { Tag = "[DEBT_NEXT]", Helper = AccessTools.Method(typeof(LazyTagsTranspilerPatch), nameof(LazyReplaceDebtNext)) },
            new TagMapping { Tag = "[REWARD_DEBT_AMMOUNT]", Helper = AccessTools.Method(typeof(LazyTagsTranspilerPatch), nameof(LazyReplaceRewardDebt)) },
            new TagMapping { Tag = "[INTEREST_REV]", Helper = AccessTools.Method(typeof(LazyTagsTranspilerPatch), nameof(LazyReplaceInterestRev)) },
            new TagMapping { Tag = "[2X_INTEREST_REV]", Helper = AccessTools.Method(typeof(LazyTagsTranspilerPatch), nameof(LazyReplaceInterest2x)) },
            new TagMapping { Tag = "[3X_INTEREST_REV]", Helper = AccessTools.Method(typeof(LazyTagsTranspilerPatch), nameof(LazyReplaceInterest3x)) },
            new TagMapping { Tag = "[K_TAROT_REWARD]", Helper = AccessTools.Method(typeof(LazyTagsTranspilerPatch), nameof(LazyReplaceTarotReward)) },
        };

        private static bool StringBuilderContains(StringBuilder sb, string tag)
        {
            int sbLen = sb.Length;
            int tagLen = tag.Length;
            if (sbLen < tagLen)
            {
                return false;
            }

            char first = tag[0];
            int limit = sbLen - tagLen;
            for (int i = 0; i <= limit; i++)
            {
                if (sb[i] != first)
                {
                    continue;
                }

                bool match = true;
                for (int j = 1; j < tagLen; j++)
                {
                    if (sb[i + j] != tag[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    return true;
                }
            }

            return false;
        }

        public static StringBuilder LazyReplaceDebtNext(StringBuilder sb)
        {
            if (!StringBuilderContains(sb, "[DEBT_NEXT]"))
            {
                return sb;
            }
            string val = GameplayData.DebtGetExt(GameplayData.DebtIndexGet() + 1).ToStringSmart() + " <sprite name=\"CoinSymbolOrange32\">";
            return sb.Replace("[DEBT_NEXT]", val);
        }

        public static StringBuilder LazyReplaceRewardDebt(StringBuilder sb)
        {
            if (!StringBuilderContains(sb, "[REWARD_DEBT_AMMOUNT]"))
            {
                return sb;
            }
            string val = GameplayData.GetRewardDeadlineDebt().ToStringSmart() + "<sprite name=\"CoinSymbolOrange64\">";
            return sb.Replace("[REWARD_DEBT_AMMOUNT]", val);
        }

        public static StringBuilder LazyReplaceInterestRev(StringBuilder sb)
        {
            if (!StringBuilderContains(sb, "[INTEREST_REV]"))
            {
                return sb;
            }
            string val = GameplayData.InterestEarnedHypotetically().ToStringSmart() + "<sprite name=\"CoinSymbolOrange32\">";
            return sb.Replace("[INTEREST_REV]", val);
        }

        private static void EnsureInterestMultStrings(out string s2x, out string s3x)
        {
            BigInteger interest = GameplayData.InterestEarnedHypotetically();
            BigIntHelper.ReadIdentity(ref interest, out int sign, out uint[] bits);

            if (_hasInterestMultCache && BigIntHelper.SameIdentity(sign, bits, _lastIntSign, _lastIntBits))
            {
                s2x = _cachedInt2xStr;
                s3x = _cachedInt3xStr;
                return;
            }

            _cachedInt2xStr = (interest.IsZero ? BigInteger.Zero : (interest * 2)).ToStringSmart() + "<sprite name=\"CoinSymbolOrange32\">";
            _cachedInt3xStr = (interest.IsZero ? BigInteger.Zero : (interest * 3)).ToStringSmart() + "<sprite name=\"CoinSymbolOrange32\">";
            _lastIntSign = sign;
            _lastIntBits = bits;
            _hasInterestMultCache = true;
            s2x = _cachedInt2xStr;
            s3x = _cachedInt3xStr;
        }

        public static StringBuilder LazyReplaceInterest2x(StringBuilder sb)
        {
            if (!StringBuilderContains(sb, "[2X_INTEREST_REV]"))
            {
                return sb;
            }
            EnsureInterestMultStrings(out string s2x, out _);
            return sb.Replace("[2X_INTEREST_REV]", s2x);
        }

        public static StringBuilder LazyReplaceInterest3x(StringBuilder sb)
        {
            if (!StringBuilderContains(sb, "[3X_INTEREST_REV]"))
            {
                return sb;
            }
            EnsureInterestMultStrings(out _, out string s3x);
            return sb.Replace("[3X_INTEREST_REV]", s3x);
        }

        public static StringBuilder LazyReplaceTarotReward(StringBuilder sb)
        {
            if (!StringBuilderContains(sb, "[K_TAROT_REWARD]"))
            {
                return sb;
            }
            string val = PowerupScript.TarotDeckRewardGet(considerEquippedState: false).ToStringSmart();
            return sb.Replace("[K_TAROT_REWARD]", val);
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            if (SbReplaceMethod == null)
            {
                return codes;
            }

            for (int i = 0; i < codes.Count; i++)
            {
                if (codes[i].opcode != OpCodes.Ldstr || codes[i].operand is not string tagStr)
                {
                    continue;
                }

                MethodInfo helper = null;
                for (int t = 0; t < LazyTags.Length; t++)
                {
                    if (LazyTags[t].Tag == tagStr)
                    {
                        helper = LazyTags[t].Helper;
                        break;
                    }
                }

                if (helper == null)
                {
                    continue;
                }

                // Locate the matching sb.Replace(tag, computed) within the next 16 instructions
                int replaceIdx = -1;
                int limit = Math.Min(codes.Count - 1, i + 16);
                for (int j = i + 1; j <= limit; j++)
                {
                    if (codes[j].Calls(SbReplaceMethod))
                    {
                        replaceIdx = j;
                        break;
                    }
                }

                if (replaceIdx < 0)
                {
                    continue;
                }

                // Keep StringBuilder on stack from preceding ldloc.0; replace [i..replaceIdx] cleanly with call helper
                codes[i].opcode = OpCodes.Call;
                codes[i].operand = helper;
                for (int j = i + 1; j <= replaceIdx; j++)
                {
                    codes[j].opcode = OpCodes.Nop;
                    codes[j].operand = null;
                }
                i = replaceIdx;
            }

            return codes;
        }
    }

    [HarmonyPatch(typeof(Strings), nameof(Strings.SetTemporaryFlag_Sanitize666And999))]
    public static class Track666999FlagPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int occurrencies)
        {
            _tracked666999Counter = occurrencies;
        }
    }

    [HarmonyPatch(typeof(Strings), nameof(Strings.SetTemporaryInspectedPowerup))]
    public static class TrackTempPowerupPatch
    {
        [HarmonyPostfix]
        public static void Postfix(PowerupScript p)
        {
            _hasTempInspectedPowerup = p != null;
        }
    }

    [HarmonyPrefix]
    public static bool Prefix(
        Strings.SantizationKind santizationKind,
        string input,
        Strings.SanitizationSubKind subKind,
        ref string __result,
        out bool __state)
    {
        if (string.IsNullOrEmpty(input))
        {
            __result = input;
            __state = false;
            return false;
        }

        // All 250+ bracketed tags in Strings.Sanitize start with '['.
        // If there is no '[', evaluate only simple inline tokens in a single pass
        // without allocating a StringBuilder or calling DebtGet/ToStringSmart.
        if (input.IndexOf('[') == -1)
        {
            bool replace666999 = _tracked666999Counter > 0;
            __result = FormatWithoutBrackets(input, santizationKind, replace666999);

            if (replace666999)
            {
                Strings.SetTemporaryFlag_Sanitize666And999(_tracked666999Counter - 1);
            }
            if (_hasTempInspectedPowerup &&
                (santizationKind == Strings.SantizationKind.all || santizationKind == Strings.SantizationKind.powerupKeywords))
            {
                Strings.SetTemporaryInspectedPowerup(null);
            }

            __state = false;
            return false;
        }

        // Strings with '[...]' fall through to original Strings.Sanitize
        __state = true;
        return true;
    }

    [HarmonyPostfix]
    public static void Postfix(
        Strings.SantizationKind santizationKind,
        ref string __result,
        bool __state)
    {
        if (!__state)
        {
            return;
        }

        // Mirror vanilla side-effects consumed by the original method
        if (_tracked666999Counter > 0)
        {
            _tracked666999Counter--;
        }
        if (_hasTempInspectedPowerup &&
            (santizationKind == Strings.SantizationKind.all || santizationKind == Strings.SantizationKind.powerupKeywords))
        {
            _hasTempInspectedPowerup = false;
        }

        if (string.IsNullOrEmpty(__result))
        {
            return;
        }

        // Universal fallback for tokens that vanilla omits in some sub-kinds (e.g. menus / powerupKeywords):
        // '@' -> Spin icon
        // '€' -> Orange Coin icon
        // Note: '#' is intentionally NOT touched here because '#' is used by TMPro hex colors (<color=#HEX>)
        if (__result.IndexOf('@') != -1)
        {
            __result = __result.Replace("@", SpriteSpin);
        }
        if (__result.IndexOf('\u20AC') != -1)
        {
            __result = __result.Replace("\u20AC", SpriteCoinOrange);
        }
    }

    private static string FormatWithoutBrackets(
        string input,
        Strings.SantizationKind santizationKind,
        bool replace666999)
    {
        bool replaceUiTokens =
            santizationKind == Strings.SantizationKind.all ||
            santizationKind == Strings.SantizationKind.ui ||
            santizationKind == Strings.SantizationKind.uiAndMenus;

        bool replaceDollar =
            replaceUiTokens ||
            santizationKind == Strings.SantizationKind.powerupKeywords ||
            santizationKind == Strings.SantizationKind.endStats;

        bool replaceDice = replaceUiTokens;

        int len = input.Length;
        int lastCopied = 0;
        bool modified = false;

        for (int i = 0; i < len; i++)
        {
            char c = input[i];
            string replacement = null;
            int consume = 1;

            switch (c)
            {
                case '$':
                    if (replaceDollar)
                    {
                        replacement = SpriteCoinWhite;
                    }
                    break;
                case '\u20AC':
                    replacement = SpriteCoinOrange;
                    break;
                case '@':
                    replacement = SpriteSpin;
                    break;
                case '#':
                    if (replaceDice)
                    {
                        replacement = SpriteDice;
                    }
                    break;
                case '6':
                    if (replace666999 && i + 2 < len && input[i + 1] == '6' && input[i + 2] == '6')
                    {
                        replacement = Red666;
                        consume = 3;
                    }
                    break;
                case '9':
                    if (replace666999 && i + 2 < len && input[i + 1] == '9' && input[i + 2] == '9')
                    {
                        replacement = Yellow999;
                        consume = 3;
                    }
                    break;
            }

            if (replacement != null)
            {
                if (!modified)
                {
                    FastSb.Clear();
                    int needed = len + 64;
                    if (FastSb.Capacity < needed)
                    {
                        FastSb.Capacity = needed;
                    }
                    modified = true;
                }

                if (i > lastCopied)
                {
                    FastSb.Append(input, lastCopied, i - lastCopied);
                }
                FastSb.Append(replacement);
                i += consume - 1;
                lastCopied = i + 1;
            }
        }

        if (!modified)
        {
            return input;
        }

        if (lastCopied < len)
        {
            FastSb.Append(input, lastCopied, len - lastCopied);
        }

        return FastSb.ToString();
    }
}
