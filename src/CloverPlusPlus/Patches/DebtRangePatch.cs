using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using CloverPlusPlus.Helpers;
using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

public static class DebtRangePatch
{
    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.DebtOutOfRangeMultiplier_Set))]
    public static class DebtMultSetEpochPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            DebtCache.BumpMultEpoch();
        }
    }

    [HarmonyPatch(typeof(GameplayData), "_Debt_RestoreFromSerialization")]
    public static class DebtRestoreEpochPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            DebtCache.BumpMultEpoch();
        }
    }

    private static class DebtCache
    {
        private struct Entry
        {
            public bool Valid;
            public ulong MultEpoch;
            public int SkeletonPerc;
            public RunModifierScript.Identifier RunMod;
            public bool IsHardcore;
            public BigInteger DebtIndex;
            public BigInteger HardcorePerc;
            public BigInteger LimboPerc;
            public BigInteger ExoticMult;
            public BigInteger Result;
            public bool HasDiv20;
            public BigInteger Div20;
        }

        private static readonly Entry[] Entries = new Entry[8];
        private static int _nextSlot;
        private static ulong _multEpoch;
        private static GameplayData _lastInstance;

        private static bool _hasPending;
        private static Entry _pendingKey;

        public static void BumpMultEpoch()
        {
            _multEpoch++;
            _hasPending = false;
        }

        private static void EnsureInstance(GameplayData instance)
        {
            if (!ReferenceEquals(instance, _lastInstance))
            {
                _lastInstance = instance;
                Array.Clear(Entries, 0, Entries.Length);
                _nextSlot = 0;
                _hasPending = false;
            }
        }

        private static Entry CaptureKey(BigInteger debtIndex)
        {
            RunModifierScript.Identifier runMod = GameplayData.RunModifier_GetCurrent();
            bool isHardcore = Data.game != null && Data.game.RunModifier_HardcoreMode_Get(runMod);
            BigInteger hardcorePerc = isHardcore ? GameplayData.HardcoreMode_GetDebtIncreasePercentage() : BigInteger.Zero;

            return new Entry
            {
                Valid = true,
                MultEpoch = _multEpoch,
                SkeletonPerc = PowerupScript.SkeletonPiecesDebtIncreasePercentage(),
                RunMod = runMod,
                IsHardcore = isHardcore,
                DebtIndex = debtIndex,
                HardcorePerc = hardcorePerc,
                LimboPerc = GameplayData.Powerup_Limbo_PercIncr,
                ExoticMult = GameplayData.Powerup_ExoticMatter_DeadlineMult,
            };
        }

        private static int FindSlot(in Entry key)
        {
            for (int i = 0; i < Entries.Length; i++)
            {
                ref readonly Entry e = ref Entries[i];
                if (e.Valid &&
                    e.MultEpoch == key.MultEpoch &&
                    e.SkeletonPerc == key.SkeletonPerc &&
                    e.RunMod == key.RunMod &&
                    e.IsHardcore == key.IsHardcore &&
                    e.DebtIndex == key.DebtIndex &&
                    e.HardcorePerc == key.HardcorePerc &&
                    e.LimboPerc == key.LimboPerc &&
                    e.ExoticMult == key.ExoticMult)
                {
                    return i;
                }
            }
            return -1;
        }

        public static bool TryGet(GameplayData instance, BigInteger debtIndex, out BigInteger result)
        {
            EnsureInstance(instance);
            Entry key = CaptureKey(debtIndex);
            int idx = FindSlot(in key);
            if (idx >= 0)
            {
                _hasPending = false;
                result = Entries[idx].Result;
                return true;
            }

            _pendingKey = key;
            _hasPending = true;
            result = BigInteger.Zero;
            return false;
        }

        public static void StorePending(BigInteger result)
        {
            if (!_hasPending)
            {
                return;
            }

            _pendingKey.Result = result;
            _pendingKey.HasDiv20 = false;
            Entries[_nextSlot] = _pendingKey;
            _nextSlot = (_nextSlot + 1) & 7;
            _hasPending = false;
        }

        public static bool TryGetCurrentDebtDiv20(GameplayData instance, BigInteger currentDebtIndex, out BigInteger div20)
        {
            // Ensure current DebtGet() is populated in cache first
            GameplayData.DebtGet();
            EnsureInstance(instance);

            Entry key = CaptureKey(currentDebtIndex);
            int idx = FindSlot(in key);
            if (idx < 0)
            {
                div20 = BigInteger.Zero;
                return false;
            }

            if (!Entries[idx].HasDiv20)
            {
                Entries[idx].Div20 = Entries[idx].Result / 20;
                Entries[idx].HasDiv20 = true;
            }

            div20 = Entries[idx].Div20;
            return true;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.DebtGetExt))]
    public static class DebtGetExtPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref BigInteger debtIndex, ref BigInteger __result)
        {
            // Guard against negative index to prevent IndexOutOfRangeException in debtsInRange[debtIndex]
            if (debtIndex < 0L)
            {
                debtIndex = 0;
            }

            GameplayData instance = GameplayData.Instance;
            if (instance == null)
            {
                return true;
            }

            if (DebtCache.TryGet(instance, debtIndex, out BigInteger cached))
            {
                __result = cached;
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(BigInteger __result)
        {
            DebtCache.StorePending(__result);
        }
    }

    [HarmonyPatch(typeof(StoreCapsuleScript), nameof(StoreCapsuleScript.RestockCost_Get))]
    public static class RestockCostPatch
    {
        private static bool _hasCached;
        private static int _lastDivSign;
        private static uint[] _lastDivBits;
        private static int _lastExtraSign;
        private static uint[] _lastExtraBits;
        private static bool _lastFraud;
        private static BigInteger _cachedCost;

        [HarmonyPrefix]
        public static bool Prefix(ref BigInteger __result)
        {
            if (GameplayData.StoreFreeRestocksGet() > 0)
            {
                __result = 0;
                return false;
            }

            GameplayData instance = GameplayData.Instance;
            if (instance == null)
            {
                return true;
            }

            BigInteger debtIndex = GameplayData.DebtIndexGet();
            if (debtIndex <= 8L)
            {
                return true;
            }

            if (!DebtCache.TryGetCurrentDebtDiv20(instance, debtIndex, out BigInteger debtDiv20))
            {
                return true;
            }

            BigInteger extra = GameplayData.StoreRestockExtraCostGet();
            bool hasFraud = PowerupScript.IsEquipped_Quick(PowerupScript.Identifier._666_Fraud);

            BigIntHelper.ReadIdentity(ref debtDiv20, out int divSign, out uint[] divBits);
            BigIntHelper.ReadIdentity(ref extra, out int exSign, out uint[] exBits);

            if (_hasCached &&
                hasFraud == _lastFraud &&
                BigIntHelper.SameIdentity(divSign, divBits, _lastDivSign, _lastDivBits) &&
                BigIntHelper.SameIdentity(exSign, exBits, _lastExtraSign, _lastExtraBits))
            {
                __result = _cachedCost;
                return false;
            }

            BigInteger result = extra.IsZero ? debtDiv20 : BigIntHelper.FastAdd(debtDiv20, extra);
            if (hasFraud)
            {
                result = result >= 0L ? (result >> 1) : (result / 2);
            }

            _lastDivSign = divSign;
            _lastDivBits = divBits;
            _lastExtraSign = exSign;
            _lastExtraBits = exBits;
            _lastFraud = hasFraud;
            _cachedCost = result;
            _hasCached = true;

            __result = result;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.DebtMissingGet))]
    public static class DebtMissingPatch
    {
        private static bool _hasCached;
        private static int _lastDebtSign;
        private static uint[] _lastDebtBits;
        private static int _lastDepositSign;
        private static uint[] _lastDepositBits;
        private static BigInteger _cachedMissing;

        [HarmonyPrefix]
        public static bool Prefix(ref BigInteger __result)
        {
            GameplayData instance = GameplayData.Instance;
            if (instance == null)
            {
                return true;
            }

            BigInteger debt = GameplayData.DebtGet();
            BigInteger deposit = GameplayData.DepositGet();

            BigIntHelper.ReadIdentity(ref debt, out int debtSign, out uint[] debtBits);
            BigIntHelper.ReadIdentity(ref deposit, out int depSign, out uint[] depBits);

            if (_hasCached &&
                BigIntHelper.SameIdentity(debtSign, debtBits, _lastDebtSign, _lastDebtBits) &&
                BigIntHelper.SameIdentity(depSign, depBits, _lastDepositSign, _lastDepositBits))
            {
                __result = _cachedMissing;
                return false;
            }

            BigInteger missing;
            if (deposit.IsZero)
            {
                missing = debt < 0L ? BigInteger.Zero : debt;
            }
            else if (BigIntHelper.FastCompare(debt, deposit) <= 0)
            {
                missing = BigInteger.Zero;
            }
            else
            {
                missing = BigIntHelper.FastSubtract(debt, deposit);
            }

            _lastDebtSign = debtSign;
            _lastDebtBits = debtBits;
            _lastDepositSign = depSign;
            _lastDepositBits = depBits;
            _cachedMissing = missing;
            _hasCached = true;

            __result = missing;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.NextDepositAmmountGet))]
    public static class NextDepositAmountPatch
    {
        private static bool _hasCached;
        private static int _lastDefSign;
        private static uint[] _lastDefBits;
        private static int _lastCoinsSign;
        private static uint[] _lastCoinsBits;
        private static int _lastDepSign;
        private static uint[] _lastDepBits;
        private static bool _lastRoundsLeftGt0;
        private static int _lastSingleSign;
        private static uint[] _lastSingleBits;
        private static int _lastMaxSpins;
        private static BigInteger _cachedAmount;

        [HarmonyPrefix]
        public static bool Prefix(bool forceDefault, ref BigInteger __result)
        {
            GameplayData instance = GameplayData.Instance;
            if (instance == null)
            {
                return true;
            }

            BigInteger debt = GameplayData.DebtGet();
            if (debt <= 1073741823L)
            {
                return true;
            }

            if (!DebtCache.TryGetCurrentDebtDiv20(instance, GameplayData.DebtIndexGet(), out BigInteger defaultDeposit))
            {
                return true;
            }

            if (forceDefault)
            {
                __result = defaultDeposit;
                return false;
            }

            BigInteger coins = GameplayData.CoinsGet();
            BigInteger deposit = GameplayData.DepositGet();
            bool roundsLeftGt0 = GameplayData.RoundsLeftToDeadline() > 0;
            BigInteger singleSpin = GameplayData.SpinCostGet_Single();
            int maxSpins = roundsLeftGt0 ? GameplayData.MaxSpins_Get() : 0;

            BigIntHelper.ReadIdentity(ref defaultDeposit, out int defSign, out uint[] defBits);
            BigIntHelper.ReadIdentity(ref coins, out int cSign, out uint[] cBits);
            BigIntHelper.ReadIdentity(ref deposit, out int pSign, out uint[] pBits);
            BigIntHelper.ReadIdentity(ref singleSpin, out int sSign, out uint[] sBits);

            if (_hasCached &&
                roundsLeftGt0 == _lastRoundsLeftGt0 &&
                maxSpins == _lastMaxSpins &&
                BigIntHelper.SameIdentity(defSign, defBits, _lastDefSign, _lastDefBits) &&
                BigIntHelper.SameIdentity(cSign, cBits, _lastCoinsSign, _lastCoinsBits) &&
                BigIntHelper.SameIdentity(pSign, pBits, _lastDepSign, _lastDepBits) &&
                BigIntHelper.SameIdentity(sSign, sBits, _lastSingleSign, _lastSingleBits))
            {
                __result = _cachedAmount;
                return false;
            }

            BigInteger missing = GameplayData.DebtMissingGet();
            BigInteger amount = (coins > 0L &&
                                 BigIntHelper.FastLessThan(coins, defaultDeposit) &&
                                 BigIntHelper.FastLessThan(coins, missing))
                ? coins
                : (BigIntHelper.FastLessThan(missing, defaultDeposit) ? missing : defaultDeposit);

            if (roundsLeftGt0 && BigIntHelper.FastGreaterThan(amount, singleSpin))
            {
                BigInteger maxCost = GameplayData.SpinCostMax_Get();
                // coins - amount < maxCost  <=>  amount + maxCost > coins (avoids allocating coins - amount!)
                bool wouldExceedReserve = (amount.Sign >= 0 && maxCost.Sign >= 0 && coins.Sign >= 0)
                    ? BigIntHelper.CompareSum(amount, maxCost, coins) > 0
                    : BigIntHelper.FastLessThan(BigIntHelper.FastSubtract(coins, amount), maxCost);

                if (wouldExceedReserve)
                {
                    amount = BigIntHelper.FastGreaterThan(coins, maxCost) ? BigIntHelper.FastSubtract(coins, maxCost) : singleSpin;
                }
            }

            _lastDefSign = defSign;
            _lastDefBits = defBits;
            _lastCoinsSign = cSign;
            _lastCoinsBits = cBits;
            _lastDepSign = pSign;
            _lastDepBits = pBits;
            _lastRoundsLeftGt0 = roundsLeftGt0;
            _lastSingleSign = sSign;
            _lastSingleBits = sBits;
            _lastMaxSpins = maxSpins;
            _cachedAmount = amount;
            _hasCached = true;

            __result = amount;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayMaster), nameof(GameplayMaster.FCall_DebtNext))]
    public static class DebtNextOptimizationPatch
    {
        private static readonly MethodInfo DebtIndexGetMethod =
            AccessTools.Method(typeof(GameplayData), nameof(GameplayData.DebtIndexGet));

        private static readonly MethodInfo OutOfRangeAmountMethod =
            AccessTools.Method(typeof(GameplayData), nameof(GameplayData.DebtOutOfRangeIndexAmmount));

        private static readonly MethodInfo SetMultMethod =
            AccessTools.Method(typeof(GameplayData), nameof(GameplayData.DebtOutOfRangeMultiplier_Set));

        private static readonly MethodInfo FastSetMultMethod =
            AccessTools.Method(typeof(DebtNextOptimizationPatch), nameof(ComputeAndSetOutOfRangeMult));

        public static void ComputeAndSetOutOfRangeMult()
        {
            BigInteger debtIndex = GameplayData.DebtIndexGet();
            int num2 = GameplayData.DebtOutOfRangeIndexAmmount(debtIndex).CastToInt();
            BigInteger bigInteger2 = BigInteger.Pow(num2, Mathf.Max(0, num2 - 3));
            if (bigInteger2 < 1L)
            {
                bigInteger2 = 1;
            }

            // Exact vanilla identity: (6 * 2^(num3 - 1))^num3 = (3^num3) << (num3 * num3)
            int num3 = num2 + Mathf.Max(0, debtIndex.CastToInt() - 15);
            BigInteger value = num3 > 0 ? BigInteger.Pow(3, num3) * bigInteger2 : bigInteger2;
            long shift = (long)num3 * num3;
            while (shift > 0)
            {
                int step = shift > int.MaxValue ? int.MaxValue : (int)shift;
                value <<= step;
                shift -= step;
            }

            GameplayData.DebtOutOfRangeMultiplier_Set(value);
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);

            if (SetMultMethod == null || OutOfRangeAmountMethod == null || FastSetMultMethod == null || DebtIndexGetMethod == null)
            {
                Plugin.Logger?.LogWarning("FCall_DebtNext transpiler skipped: reflection lookup failed.");
                return codes;
            }

            int setIdx = -1;
            for (int i = 0; i < codes.Count; i++)
            {
                if (codes[i].Calls(SetMultMethod))
                {
                    if (setIdx != -1)
                    {
                        Plugin.Logger?.LogWarning("FCall_DebtNext transpiler skipped: multiple DebtOutOfRangeMultiplier_Set calls.");
                        return codes;
                    }
                    setIdx = i;
                }
            }

            if (setIdx <= 0 || setIdx + 1 >= codes.Count)
            {
                Plugin.Logger?.LogWarning("FCall_DebtNext transpiler skipped: DebtOutOfRangeMultiplier_Set not found.");
                return codes;
            }

            FieldInfo labelsField = AccessTools.Field(typeof(CodeInstruction), "labels");
            var afterSetLabels = labelsField?.GetValue(codes[setIdx + 1]) as IList;
            if (afterSetLabels == null)
            {
                Plugin.Logger?.LogWarning("FCall_DebtNext transpiler skipped: unable to read CodeInstruction.labels.");
                return codes;
            }

            int branchIdx = -1;
            bool sawOutOfRangeAmount = false;

            for (int i = setIdx - 1; i >= 0; i--)
            {
                if (codes[i].Calls(OutOfRangeAmountMethod))
                {
                    sawOutOfRangeAmount = true;
                }

                if ((codes[i].opcode == OpCodes.Brfalse || codes[i].opcode == OpCodes.Brfalse_S) &&
                    codes[i].operand != null &&
                    afterSetLabels.Contains(codes[i].operand))
                {
                    branchIdx = i;
                    break;
                }
            }

            if (branchIdx == -1 || !sawOutOfRangeAmount || branchIdx + 1 > setIdx)
            {
                Plugin.Logger?.LogWarning("FCall_DebtNext transpiler skipped: expected out-of-range branch pattern not found.");
                return codes;
            }

            // Replace only the slow BigInteger loop inside `if (isOutOfRange) { ... }` in-place
            // so existing labels/blocks on the first instruction stay intact.
            codes[branchIdx + 1].opcode = OpCodes.Call;
            codes[branchIdx + 1].operand = FastSetMultMethod;

            int tailCount = setIdx - (branchIdx + 1);
            if (tailCount > 0)
            {
                codes.RemoveRange(branchIdx + 2, tailCount);
            }

            return codes;
        }
    }
}
