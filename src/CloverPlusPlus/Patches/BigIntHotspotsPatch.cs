using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using CloverPlusPlus.Helpers;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

public static class BigIntHotspotsPatch
{
    [HarmonyPatch(typeof(GameplayMaster), nameof(GameplayMaster.IsDeathCondition))]
    public static class IsDeathConditionPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(bool considerCoins, bool considerRounds, ref bool __result)
        {
            // Fast-exit when rounds remain: avoids allocating Coins+Interest and Debt-Deposit BigIntegers every frame
            if (considerRounds && GameplayData.RoundsLeftToDeadline() > 0)
            {
                __result = false;
                return false;
            }

            if (!considerCoins)
            {
                __result = true;
                return false;
            }

            BigInteger coins = GameplayData.CoinsGet();
            BigInteger interest = GameplayData.InterestEarnedGet();
            BigInteger debt = GameplayData.DebtGet();
            BigInteger deposit = GameplayData.DepositGet();

            if (interest.IsZero && deposit.IsZero)
            {
                __result = BigIntHelper.FastLessThan(coins, debt);
                return false;
            }

            if (interest.IsZero && deposit > 0L && BigIntHelper.FastCompare(coins, debt) >= 0)
            {
                __result = false;
                return false;
            }

            if (deposit.IsZero && interest > 0L && BigIntHelper.FastCompare(coins, debt) >= 0)
            {
                __result = false;
                return false;
            }

            BigInteger totalCoins = interest.IsZero ? coins : BigIntHelper.FastAdd(coins, interest);
            BigInteger missingDebt = deposit.IsZero ? debt : BigIntHelper.FastSubtract(debt, deposit);
            __result = BigIntHelper.FastLessThan(totalCoins, missingDebt);
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.InterestEarnedHypotetically))]
    public static class InterestEarnedHypoteticallyPatch
    {
        private static bool _hasCached;
        private static int _lastDepositSign;
        private static uint[] _lastDepositBits;
        private static int _lastRate;
        private static BigInteger _cachedResult;

        [HarmonyPrefix]
        public static bool Prefix(ref BigInteger __result)
        {
            GameplayData instance = GameplayData.Instance;
            if (instance == null)
            {
                __result = BigInteger.Zero;
                return false;
            }

            BigInteger deposit = GameplayData.DepositGet();
            if (deposit.IsZero)
            {
                __result = BigInteger.Zero;
                return false;
            }

            int rate = (int)GameplayData.InterestRateGet();
            BigIntHelper.ReadIdentity(ref deposit, out int sign, out uint[] bits);

            if (_hasCached &&
                rate == _lastRate &&
                BigIntHelper.SameIdentity(sign, bits, _lastDepositSign, _lastDepositBits))
            {
                __result = _cachedResult;
                return false;
            }

            BigInteger res = BigIntHelper.FastMulDiv100(deposit, rate);
            _lastDepositSign = sign;
            _lastDepositBits = bits;
            _lastRate = rate;
            _cachedResult = res;
            _hasCached = true;

            __result = res;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayMaster), "PreparationPhaseBehaviour")]
    public static class PreparationPhaseDealPatch
    {
        private static readonly MethodInfo BigIntAddMethod =
            AccessTools.Method(typeof(BigInteger), "op_Addition", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo BigIntLessThanMethod =
            AccessTools.Method(typeof(BigInteger), "op_LessThan", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo DealEvalMethod =
            AccessTools.Method(typeof(GameplayMaster), nameof(GameplayMaster.MemoryPack_DealIsOff_EvaluateFlag), new[] { typeof(bool) });

        private static readonly MethodInfo FastDealCheckMethod =
            AccessTools.Method(typeof(PreparationPhaseDealPatch), nameof(ShouldTriggerDealOffByCoins));

        private static bool _hasCached;
        private static int _lastCoinsSign;
        private static uint[] _lastCoinsBits;
        private static int _lastDepositSign;
        private static uint[] _lastDepositBits;
        private static int _lastDebtSign;
        private static uint[] _lastDebtBits;
        private static bool _cachedResult;

        public static bool ShouldTriggerDealOffByCoins(BigInteger coins, BigInteger deposit, BigInteger debt)
        {
            // Vanilla MemoryPack_DealIsOff_EvaluateFlag exits immediately when DealIsAvailable is false.
            if (!GameplayData.RunModifier_DealIsAvailable_Get())
            {
                return false;
            }

            BigIntHelper.ReadIdentity(ref coins, out int cSign, out uint[] cBits);
            BigIntHelper.ReadIdentity(ref deposit, out int pSign, out uint[] pBits);
            BigIntHelper.ReadIdentity(ref debt, out int dSign, out uint[] dBits);

            if (_hasCached &&
                BigIntHelper.SameIdentity(cSign, cBits, _lastCoinsSign, _lastCoinsBits) &&
                BigIntHelper.SameIdentity(pSign, pBits, _lastDepositSign, _lastDepositBits) &&
                BigIntHelper.SameIdentity(dSign, dBits, _lastDebtSign, _lastDebtBits))
            {
                return _cachedResult;
            }

            bool result = BigIntHelper.CompareSum(coins, deposit, debt) < 0;
            _lastCoinsSign = cSign;
            _lastCoinsBits = cBits;
            _lastDepositSign = pSign;
            _lastDepositBits = pBits;
            _lastDebtSign = dSign;
            _lastDebtBits = dBits;
            _cachedResult = result;
            _hasCached = true;
            return result;
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            if (BigIntAddMethod == null || BigIntLessThanMethod == null || DealEvalMethod == null || FastDealCheckMethod == null)
            {
                return codes;
            }

            for (int i = 0; i + 5 < codes.Count; i++)
            {
                if (codes[i].Calls(BigIntAddMethod) &&
                    codes[i + 2].Calls(BigIntLessThanMethod) &&
                    codes[i + 5].Calls(DealEvalMethod))
                {
                    // Keep instruction count and labels intact: stack at i+2 has [coins, deposit, debt] -> [bool]
                    codes[i].opcode = OpCodes.Nop;
                    codes[i].operand = null;
                    codes[i + 2].operand = FastDealCheckMethod;
                    break;
                }
            }

            return codes;
        }
    }

    internal static class FastComparisonTranspilerHelper
    {
        private static readonly MethodInfo BigIntInequality =
            AccessTools.Method(typeof(BigInteger), "op_Inequality", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo BigIntEquality =
            AccessTools.Method(typeof(BigInteger), "op_Equality", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo BigIntLessThan =
            AccessTools.Method(typeof(BigInteger), "op_LessThan", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo BigIntGreaterThan =
            AccessTools.Method(typeof(BigInteger), "op_GreaterThan", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo FastNotEqual =
            AccessTools.Method(typeof(BigIntHelper), nameof(BigIntHelper.FastNotEqual));

        private static readonly MethodInfo FastEqual =
            AccessTools.Method(typeof(BigIntHelper), nameof(BigIntHelper.FastEquals));

        private static readonly MethodInfo FastLessThan =
            AccessTools.Method(typeof(BigIntHelper), nameof(BigIntHelper.FastLessThan));

        private static readonly MethodInfo FastGreaterThan =
            AccessTools.Method(typeof(BigIntHelper), nameof(BigIntHelper.FastGreaterThan));

        public static IEnumerable<CodeInstruction> ReplaceBigIntComparisons(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instr in instructions)
            {
                if (instr.Calls(BigIntInequality))
                {
                    instr.operand = FastNotEqual;
                }
                else if (instr.Calls(BigIntEquality))
                {
                    instr.operand = FastEqual;
                }
                else if (instr.Calls(BigIntLessThan))
                {
                    instr.operand = FastLessThan;
                }
                else if (instr.Calls(BigIntGreaterThan))
                {
                    instr.operand = FastGreaterThan;
                }

                yield return instr;
            }
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.CoinsAdd))]
    public static class CoinsAddPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(BigInteger value, bool addToStats)
        {
            GameplayData instance = GameplayData.Instance;
            if (instance != null)
            {
                GameplayData.CoinsSet(BigIntHelper.FastAdd(GameplayData.CoinsGet(), value));
                if (addToStats && value > 0L)
                {
                    GameplayData.Stats_CoinsEarned_Add(value);
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.DepositAdd))]
    public static class DepositAddPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(BigInteger value)
        {
            if (GameplayData.Instance != null)
            {
                GameplayData.DepositSet(BigIntHelper.FastAdd(GameplayData.DepositGet(), value));
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.Stats_CoinsEarned_Add))]
    public static class StatsCoinsEarnedAddPatch
    {
        private static readonly AccessTools.FieldRef<GameplayData, BigInteger> StatsCoinsEarnedRef =
            AccessTools.FieldRefAccess<GameplayData, BigInteger>("stats_CoinsEarned");

        [HarmonyPrefix]
        public static bool Prefix(BigInteger value)
        {
            GameplayData instance = GameplayData.Instance;
            if (instance != null)
            {
                ref BigInteger earned = ref StatsCoinsEarnedRef(instance);
                earned = BigIntHelper.FastAdd(earned, value);
                if (earned < 0L)
                {
                    earned = 0;
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GeneralUiScript), "Update")]
    public static class GeneralUiComparisonPatch
    {
        private static readonly AccessTools.FieldRef<GeneralUiScript, BigInteger> CoinsOldRef =
            AccessTools.FieldRefAccess<GeneralUiScript, BigInteger>("coinsOld");

        private static readonly AccessTools.FieldRef<GeneralUiScript, bool> CoinsInstantUpdateRef =
            AccessTools.FieldRefAccess<GeneralUiScript, bool>("coinsInstantUpdate");

        private static readonly AccessTools.FieldRef<GeneralUiScript, bool> CoinsUpdateAgainRef =
            AccessTools.FieldRefAccess<GeneralUiScript, bool>("coinsUpdateAgain");

        private static readonly AccessTools.FieldRef<GeneralUiScript, float> CoinsAddTimerRef =
            AccessTools.FieldRefAccess<GeneralUiScript, float>("coinsAddTimer");

        private static readonly AccessTools.FieldRef<GeneralUiScript, UnityEngine.Vector2> CoinsTextOffsetRef =
            AccessTools.FieldRefAccess<GeneralUiScript, UnityEngine.Vector2>("coinsTextOffset");

        private static readonly MethodInfo BigIntSubMethod =
            AccessTools.Method(typeof(BigInteger), "op_Subtraction", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly FieldInfo CoinsOldField =
            AccessTools.Field(typeof(GeneralUiScript), "coinsOld");

        private static readonly FieldInfo CoinsInstantField =
            AccessTools.Field(typeof(GeneralUiScript), "coinsInstantUpdate");

        private static readonly MethodInfo UpdateCoinsUiMethod =
            AccessTools.Method(typeof(GeneralUiComparisonPatch), nameof(UpdateCoinsUiFast));

        private static readonly long[] StepThresholds =
        {
            100000000L, 10000000L, 1000000L, 100000L, 10000L, 1000L, 100L, 15L, 0L
        };

        private static readonly long[] StepAmounts =
        {
            100000000L, 10000000L, 1000000L, 100000L, 10000L, 1000L, 100L, 10L, 1L
        };

        public static bool UpdateCoinsUiFast(GeneralUiScript self, BigInteger coins, GameplayMaster.GamePhase gamePhase)
        {
            ref BigInteger coinsOld = ref CoinsOldRef(self);
            ref bool coinsInstant = ref CoinsInstantUpdateRef(self);
            ref bool coinsUpdateAgain = ref CoinsUpdateAgainRef(self);

            int cmp = BigIntHelper.FastCompare(coins, coinsOld);
            long smallAbs = 0;
            bool fitsInt = !coinsInstant &&
                           BigIntHelper.TryGetAbsDiffInt64(coins, coinsOld, out smallAbs) &&
                           smallAbs <= 2147483647L;

            if (fitsInt)
            {
                long stepAbs = 0;
                for (int i = 0; i < StepThresholds.Length; i++)
                {
                    if (smallAbs > StepThresholds[i])
                    {
                        stepAbs = StepAmounts[i];
                        break;
                    }
                }

                string oldStr = coinsOld.ToStringSmart();
                if (smallAbs > 0)
                {
                    string absStr = smallAbs <= 999999999999L ? smallAbs.ToString("n0") : ((BigInteger)smallAbs).ToString("E4");
                    self.textCoin.text = oldStr + " <sprite name=\"CoinSymbolOrange32\">   " + (cmp < 0 ? "-" : "+") + absStr + "<sprite name=\"CoinSymbolOrange32\">";
                }
                else
                {
                    self.textCoin.text = oldStr + " <sprite name=\"CoinSymbolOrange32\">";
                }

                if (stepAbs != 0)
                {
                    long signedStep = cmp < 0 ? -stepAbs : stepAbs;
                    coinsOld = BigIntHelper.FastAdd(coinsOld, (BigInteger)signedStep);
                }

                if (!coinsUpdateAgain)
                {
                    if (cmp > 0)
                    {
                        CoinsAddTimerRef(self) += 1f;
                        CoinsTextOffsetRef(self).y = 5f;
                    }
                    else if (cmp < 0)
                    {
                        CoinsAddTimerRef(self) += gamePhase == GameplayMaster.GamePhase.gambling ? 0.25f : 0.05f;
                        CoinsTextOffsetRef(self).y = -5f;
                    }
                }

                coinsUpdateAgain = smallAbs > 0;
                coinsInstant = false;
                return true;
            }

            // Huge delta (> int.MaxValue) or instant update: skip intermediate BigInteger difference & addition allocations
            string curOldStr = coinsOld.ToStringSmart();
            if (cmp != 0)
            {
                string diffStr = BigIntHelper.FormatAbsDiffSmart(coins, coinsOld);
                self.textCoin.text = curOldStr + " <sprite name=\"CoinSymbolOrange32\">   " + (cmp < 0 ? "-" : "+") + diffStr + "<sprite name=\"CoinSymbolOrange32\">";
            }
            else
            {
                self.textCoin.text = curOldStr + " <sprite name=\"CoinSymbolOrange32\">";
            }

            coinsOld = coins;

            if (!coinsUpdateAgain)
            {
                if (cmp > 0)
                {
                    CoinsAddTimerRef(self) += 1f;
                    CoinsTextOffsetRef(self).y = 5f;
                }
                else if (cmp < 0)
                {
                    CoinsAddTimerRef(self) += gamePhase == GameplayMaster.GamePhase.gambling ? 0.25f : 0.05f;
                    CoinsTextOffsetRef(self).y = -5f;
                }
            }

            coinsUpdateAgain = cmp != 0;
            coinsInstant = false;
            return true;
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            if (BigIntSubMethod != null && CoinsOldField != null && CoinsInstantField != null && UpdateCoinsUiMethod != null)
            {
                // Locate [IL_0104: ldloc.s 4, ldarg.0, ldfld coinsOld, call BigInteger.op_Subtraction] .. [IL_03c2: stfld coinsInstantUpdate]
                int subIdx = -1;
                int startIdx = -1;
                int endIdx = -1;
                for (int i = 3; i < codes.Count; i++)
                {
                    if (codes[i].Calls(BigIntSubMethod) &&
                        codes[i - 1].LoadsField(CoinsOldField) &&
                        codes[i - 2].opcode == OpCodes.Ldarg_0 &&
                        codes[i - 3].opcode == OpCodes.Ldloc_S)
                    {
                        subIdx = i;
                        startIdx = i - 3;
                        break;
                    }
                }

                if (startIdx >= 0)
                {
                    for (int i = subIdx + 1; i < codes.Count; i++)
                    {
                        if (codes[i].StoresField(CoinsInstantField))
                        {
                            endIdx = i;
                            break;
                        }
                    }
                }

                // Locate stloc.3 (`flag3 = true`) just before `stfld coinsInstantUpdate`
                int flagStoreIdx = -1;
                if (endIdx > startIdx)
                {
                    for (int i = endIdx - 1; i > startIdx; i--)
                    {
                        if (codes[i].opcode == OpCodes.Stloc_3)
                        {
                            flagStoreIdx = i;
                            break;
                        }
                    }
                }

                if (startIdx >= 0 && endIdx > startIdx && flagStoreIdx > startIdx)
                {
                    object coinsLocalOperand = codes[startIdx].operand;
                    codes[startIdx].opcode = OpCodes.Ldarg_0;
                    codes[startIdx].operand = null;
                    codes[startIdx + 1].opcode = OpCodes.Ldloc_S;
                    codes[startIdx + 1].operand = coinsLocalOperand;
                    codes[startIdx + 2].opcode = OpCodes.Ldloc_0;
                    codes[startIdx + 2].operand = null;
                    codes[startIdx + 3].opcode = OpCodes.Call;
                    codes[startIdx + 3].operand = UpdateCoinsUiMethod;
                    codes[startIdx + 4].opcode = OpCodes.Stloc_3;
                    codes[startIdx + 4].operand = null;

                    for (int j = startIdx + 5; j <= endIdx; j++)
                    {
                        codes[j].opcode = OpCodes.Nop;
                        codes[j].operand = null;
                    }
                }
            }

            return FastComparisonTranspilerHelper.ReplaceBigIntComparisons(codes);
        }
    }

    [HarmonyPatch(typeof(ATMScript), nameof(ATMScript.UpdateStrings))]
    public static class AtmUpdateStringsPatch
    {
        private static readonly AccessTools.FieldRef<ATMScript, float> InterestOldRef =
            AccessTools.FieldRefAccess<ATMScript, float>("interestOld");

        private static readonly AccessTools.FieldRef<ATMScript, BigInteger> HypoInterestOldRef =
            AccessTools.FieldRefAccess<ATMScript, BigInteger>("hypoteticalInterestOld");

        private static readonly MethodInfo InterestRateGetMethod =
            AccessTools.Method(typeof(GameplayData), nameof(GameplayData.InterestRateGet));

        private static readonly MethodInfo InterestHypoMethod =
            AccessTools.Method(typeof(GameplayData), nameof(GameplayData.InterestEarnedHypotetically));

        private static readonly MethodInfo UnlockMethod =
            AccessTools.Method(typeof(PowerupScript), nameof(PowerupScript.Unlock));

        private static readonly MethodInfo FastInterestUiMethod =
            AccessTools.Method(typeof(AtmUpdateStringsPatch), nameof(UpdateInterestDisplayFast));

        private static ATMScript _lastAtm;
        private static int _lastDepSign;
        private static uint[] _lastDepBits;
        private static float _lastRate;

        public static void UpdateInterestDisplayFast(ATMScript self, bool forceUpdate)
        {
            float rate = GameplayData.InterestRateGet();
            BigInteger deposit = GameplayData.DepositGet();

            ref float interestOld = ref InterestOldRef(self);
            ref BigInteger hypoOld = ref HypoInterestOldRef(self);

            uint[] depBits = BigIntHelper.BitsRef(ref deposit);
            if (depBits == null || depBits.Length <= 4)
            {
                BigInteger val = GameplayData.InterestEarnedHypotetically();
                if (rate != interestOld || BigIntHelper.FastNotEqual(hypoOld, val) || forceUpdate)
                {
                    self.textInterest.text = rate.ToString("0.0") + "% (" + val.ToStringSmart() + "<sprite name=\"CoinSymbolOrange32\">)";
                    interestOld = rate;
                    hypoOld = val;
                    _lastAtm = null;
                    if (rate >= 30f)
                    {
                        PowerupScript.Unlock(PowerupScript.Identifier.Wolf);
                    }
                }
                return;
            }

            int depSign = BigIntHelper.SignRef(ref deposit);
            if (!forceUpdate &&
                ReferenceEquals(self, _lastAtm) &&
                rate == _lastRate &&
                rate == interestOld &&
                BigIntHelper.SameIdentity(depSign, depBits, _lastDepSign, _lastDepBits))
            {
                return;
            }

            string formatted = BigIntHelper.FormatMulDiv100Smart(deposit, (int)rate);
            self.textInterest.text = rate.ToString("0.0") + "% (" + formatted + "<sprite name=\"CoinSymbolOrange32\">)";
            interestOld = rate;
            hypoOld = BigInteger.MinusOne;

            _lastAtm = self;
            _lastDepSign = depSign;
            _lastDepBits = depBits;
            _lastRate = rate;

            if (rate >= 30f)
            {
                PowerupScript.Unlock(PowerupScript.Identifier.Wolf);
            }
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            if (InterestRateGetMethod != null && InterestHypoMethod != null && UnlockMethod != null && FastInterestUiMethod != null)
            {
                int startIdx = -1;
                int endIdx = -1;
                for (int i = 0; i + 2 < codes.Count; i++)
                {
                    if (codes[i].Calls(InterestRateGetMethod) && codes[i + 2].Calls(InterestHypoMethod))
                    {
                        startIdx = i;
                        break;
                    }
                }

                if (startIdx >= 0)
                {
                    for (int i = startIdx + 3; i + 1 < codes.Count; i++)
                    {
                        if (codes[i].Calls(UnlockMethod) && codes[i + 1].opcode == OpCodes.Pop)
                        {
                            endIdx = i + 1;
                            break;
                        }
                    }
                }

                if (startIdx >= 0 && endIdx > startIdx)
                {
                    codes[startIdx].opcode = OpCodes.Ldarg_0;
                    codes[startIdx].operand = null;
                    codes[startIdx + 1].opcode = OpCodes.Ldarg_1;
                    codes[startIdx + 1].operand = null;
                    codes[startIdx + 2].opcode = OpCodes.Call;
                    codes[startIdx + 2].operand = FastInterestUiMethod;

                    for (int j = startIdx + 3; j <= endIdx; j++)
                    {
                        codes[j].opcode = OpCodes.Nop;
                        codes[j].operand = null;
                    }
                }
            }

            return FastComparisonTranspilerHelper.ReplaceBigIntComparisons(codes);
        }
    }

    [HarmonyPatch(typeof(PromptGuideScript), "Update")]
    public static class PromptGuideComparisonPatch
    {
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            FastComparisonTranspilerHelper.ReplaceBigIntComparisons(instructions);
    }

    [HarmonyPatch(typeof(PromptGuideScript), nameof(PromptGuideScript.SetGuideType))]
    public static class PromptGuideSetGuideTypePatch
    {
        private static readonly MethodInfo BigIntSubMethod =
            AccessTools.Method(typeof(BigInteger), "op_Subtraction", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo BigIntGeMethod =
            AccessTools.Method(typeof(BigInteger), "op_GreaterThanOrEqual", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo BigIntLtMethod =
            AccessTools.Method(typeof(BigInteger), "op_LessThan", new[] { typeof(BigInteger), typeof(BigInteger) });

        private static readonly MethodInfo IsGeDiffMethod =
            AccessTools.Method(typeof(BigIntHelper), nameof(BigIntHelper.IsGreaterOrEqualDiff));

        private static readonly MethodInfo IsDiffLtMethod =
            AccessTools.Method(typeof(BigIntHelper), nameof(BigIntHelper.IsDiffLessThan));

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            if (BigIntSubMethod == null || BigIntGeMethod == null || BigIntLtMethod == null || IsGeDiffMethod == null || IsDiffLtMethod == null)
            {
                return codes;
            }

            for (int i = 0; i + 2 < codes.Count; i++)
            {
                if (!codes[i].Calls(BigIntSubMethod))
                {
                    continue;
                }

                // Pattern 1 (atm_insertCoin): val >= (debt - deposit)  [sub, call >=]
                if (codes[i + 1].Calls(BigIntGeMethod))
                {
                    codes[i].opcode = OpCodes.Nop;
                    codes[i].operand = null;
                    codes[i + 1].operand = IsGeDiffMethod;
                }
                // Pattern 2 (store_refresh): (coins - cost) < SpinCostMax_Get()  [sub, call SpinCostMax_Get, call <]
                else if (codes[i + 2].Calls(BigIntLtMethod))
                {
                    codes[i].opcode = OpCodes.Nop;
                    codes[i].operand = null;
                    codes[i + 2].operand = IsDiffLtMethod;
                }
            }

            return FastComparisonTranspilerHelper.ReplaceBigIntComparisons(codes);
        }
    }
}
