using System;
using System.Numerics;
using System.Text;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

public static class CloverTicketsPatch
{
    private const string CloverSprite = "<sprite name=\"CloverTicket\">";

    private static long ClampToLong(BigInteger value)
    {
        if (value > long.MaxValue)
        {
            return long.MaxValue;
        }
        if (value < long.MinValue)
        {
            return long.MinValue;
        }
        return (long)value;
    }
    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.CloverTicketsAdd))]
    public static class TicketsAddPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(long value, bool addToStats)
        {
            if (GameplayData.Instance != null)
            {
                long current = GameplayData.CloverTicketsGet();
                long next;

                // Prevent 64-bit signed integer overflow wrapping into negative and zeroing out
                if (value > 0 && current > 0 && long.MaxValue - current < value)
                {
                    next = long.MaxValue; // Saturation clamp
                }
                else
                {
                    next = current + value;
                    if (next < 0)
                    {
                        next = 0;
                    }
                }

                GameplayData.CloverTicketsSet(next);

                if (addToStats && value > 0)
                {
                    GameplayData.Stats_TicketsEarned_Add(value);
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.Stats_TicketsEarned_Add))]
    public static class StatsTicketsEarnedAddPatch
    {
        private static readonly AccessTools.FieldRef<GameplayData, long> StatsTicketsEarnedRef =
            AccessTools.FieldRefAccess<GameplayData, long>("stats_TicketsEarned");

        [HarmonyPrefix]
        public static bool Prefix(long ammount)
        {
            var instance = GameplayData.Instance;
            if (instance != null && ammount > 0)
            {
                long current = StatsTicketsEarnedRef(instance);
                long next;
                if (current > 0 && long.MaxValue - current < ammount)
                {
                    next = long.MaxValue; // Saturation clamp
                }
                else
                {
                    next = current + ammount;
                    if (next < 0)
                    {
                        next = 0L;
                    }
                }
                StatsTicketsEarnedRef(instance) = next;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.CloverTicketsSet))]
    public static class TicketsSetPatch
    {
        [HarmonyPrefix]
        public static void Prefix(ref long value)
        {
            // If negative due to an integer overflow in a previous save, recover to long.MaxValue
            if (value < -1000000000L)
            {
                value = long.MaxValue;
            }
            else if (value < 0)
            {
                value = 0L;
            }
        }
    }

    [HarmonyPatch(typeof(TicketMachineScript), "Start")]
    public static class TicketMachineStartPatch
    {
        private static readonly AccessTools.FieldRef<TicketMachineScript, long> CloverTicketsOldRef =
            AccessTools.FieldRefAccess<TicketMachineScript, long>("cloverTicketsOld");

        [HarmonyPostfix]
        public static void Postfix(TicketMachineScript __instance)
        {
            if (__instance != null)
            {
                // Synchronize ticket machine to current balance on start to prevent phantom dispense animation
                CloverTicketsOldRef(__instance) = GameplayData.CloverTicketsGet();
            }
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.DeadlineReward_CloverTickets))]
    public static class DeadlineRewardCloverTicketsPatch
    {
        internal static long LastBaseReward;

        [HarmonyPrefix]
        public static bool Prefix(int extraRounds, ref long __result)
        {
            BigInteger total = (BigInteger)GameplayData.CloverTickets_BonusRoundsLeft_Get()
                * extraRounds
                * PowerupScript.EvilDealBonusMultiplier();
            __result = ClampToLong(total);
            LastBaseReward = __result;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameplayData), nameof(GameplayData.DeadlineReward_CloverTickets_Extras))]
    public static class DeadlineRewardCloverTicketsExtrasPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(bool rewardTime, ref long __result)
        {
            long modBonus = PowerupScript.ModifiedPowerups_GetTicketsBonus();
            long potBonus = PowerupScript.CloverPotTicketsBonus(considerEquippedState: true, rewardTime);
            long jimboBonus = GameplayData.Powerup_Jimbo_IsAbilityAvailable(GameplayData.JimboAbility.Good_Tickets, considerEquippedState: true)
                ? 3L
                : 0L;

            BigInteger total = ((BigInteger)modBonus + potBonus + jimboBonus) * PowerupScript.EvilDealBonusMultiplier();
            long result = ClampToLong(total);

            // ATMScript.DebtClearCoroutine adds base + extras(true) in unchecked long before CloverTicketsAdd.
            if (rewardTime && DeadlineRewardCloverTicketsPatch.LastBaseReward > 0)
            {
                long maxSafeExtras = long.MaxValue - DeadlineRewardCloverTicketsPatch.LastBaseReward;
                if (result > maxSafeExtras)
                {
                    result = maxSafeExtras;
                }
            }

            __result = result;
            return false;
        }
    }

    [HarmonyPatch(typeof(DeadlineBonusScreen), nameof(DeadlineBonusScreen.UpdateValues))]
    public static class DeadlineBonusScreenUpdateValuesPatch
    {
        private static readonly AccessTools.FieldRef<DeadlineBonusScreen, StringBuilder> SbRef =
            AccessTools.FieldRefAccess<DeadlineBonusScreen, StringBuilder>("sb");

        [HarmonyPostfix]
        public static void Postfix()
        {
            var screen = DeadlineBonusScreen.instance;
            if (screen == null || screen.bodyText_Tickets == null)
            {
                return;
            }

            int extraRounds = GameplayData.RoundsLeftToDeadline();
            long baseTickets = GameplayData.DeadlineReward_CloverTickets(extraRounds);
            long extraTickets = GameplayData.DeadlineReward_CloverTickets_Extras(rewardTime: false);

            var sb = SbRef(screen);
            sb.Clear();
            sb.Append(((BigInteger)baseTickets).ToStringSmart());
            if (extraTickets > 0)
            {
                sb.Append("+");
                sb.Append(((BigInteger)extraTickets).ToStringSmart());
            }
            sb.Append(CloverSprite);
            screen.bodyText_Tickets.text = sb.ToString();
        }
    }

    [HarmonyPatch(typeof(GeneralUiScript), "Update")]
    public static class TicketsUiAnimationPatch
    {
        private const long CoinSnapThreshold = 2147483647L; // int.MaxValue, matches Coins in GeneralUiScript

        private struct TickState
        {
            public bool WillTick;
            public bool WasUpdateAgain;
            public long OrigOld;
            public long OrigDiff;
        }

        private static GeneralUiScript _initializedUiInstance;
        private static TickState _tickState;

        [HarmonyPrefix]
        public static void Prefix(
            GeneralUiScript __instance,
            ref long ___ticketsOld,
            ref float ___ticketsAddTimer,
            ref bool ___ticketsUpdateAgain)
        {
            _tickState = default;

            if (__instance == null || !Panik.Tick.IsGameRunning || !Panik.PlatformMaster.IsInitialized())
            {
                return;
            }

            long currentTickets = GameplayData.CloverTicketsGet();

            // 1. One-time sync per GeneralUiScript instance (on startup / save load)
            //    Avoids triggering if the player later spends tickets down to 0 during gameplay.
            if (_initializedUiInstance != __instance)
            {
                _initializedUiInstance = __instance;
                if (___ticketsOld == 0 && currentTickets > 0)
                {
                    ___ticketsOld = currentTickets;
                    ___ticketsAddTimer = 0f;
                    ___ticketsUpdateAgain = false;
                    if (__instance.textTickets != null)
                    {
                        __instance.textTickets.text = ((BigInteger)currentTickets).ToStringSmart() + " " + CloverSprite;
                    }
                    return;
                }
            }

            // 2. Capture state only on frames when GeneralUiScript.Update() will execute a ticket tick
            bool needsUpdate = ___ticketsOld != currentTickets || ___ticketsUpdateAgain;
            if (!needsUpdate || ___ticketsAddTimer - Panik.Tick.Time > 0f)
            {
                return;
            }

            _tickState.WillTick = true;
            _tickState.WasUpdateAgain = ___ticketsUpdateAgain;
            _tickState.OrigOld = ___ticketsOld;
            _tickState.OrigDiff = currentTickets - ___ticketsOld;
        }

        [HarmonyPostfix]
        public static void Postfix(
            GeneralUiScript __instance,
            ref long ___ticketsOld,
            ref float ___ticketsAddTimer,
            ref bool ___ticketsUpdateAgain)
        {
            if (!_tickState.WillTick || __instance == null || __instance.textTickets == null)
            {
                return;
            }

            long origOld = _tickState.OrigOld;
            long origDiff = _tickState.OrigDiff;
            long absDiff = origDiff < 0 ? -origDiff : origDiff;

            // Match Coins: if delta > int.MaxValue, jump ticketsOld to current balance in 1 step
            // while keeping ticketsUpdateAgain = true so the +/- delta clears on the next tick.
            if (absDiff > CoinSnapThreshold)
            {
                ___ticketsOld = GameplayData.CloverTicketsGet();
                ___ticketsUpdateAgain = true;
            }

            // Match Coins pause duration on the initial tick (vanilla uses +3f on gain and +0f on spend)
            if (!_tickState.WasUpdateAgain)
            {
                if (origDiff > 0)
                {
                    ___ticketsAddTimer -= 2f; // +3f -> +1f (1.05s total, same as Coins)
                }
                else if (origDiff < 0)
                {
                    ___ticketsAddTimer += GameplayMaster.GetGamePhase() == GameplayMaster.GamePhase.gambling
                        ? 0.25f
                        : 0.05f;
                }
            }

            // Format both the balance and the +/- delta with ToStringSmart whenever either exceeds 12 digits
            if (origOld > 999999999999L || origOld < -999999999999L || absDiff > 999999999999L)
            {
                string text = ((BigInteger)origOld).ToStringSmart() + " " + CloverSprite;
                if (absDiff > 0)
                {
                    string signStr = origDiff < 0 ? "-" : "+";
                    text = ((BigInteger)absDiff).ToStringSmart() + CloverSprite + signStr + "   " + text;
                }
                __instance.textTickets.text = text;
            }
        }
    }
}
