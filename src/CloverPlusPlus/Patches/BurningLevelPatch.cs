using System.Numerics;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(SlotMachineScript), nameof(SlotMachineScript.BurningLevelSet))]
public static class BurningLevelPatch
{
    [HarmonyPrefix]
    public static bool Prefix(BigInteger currentSpinCoins, ref int ____burningLevel)
    {
        BigInteger debt = GameplayData.DebtGet();
        if (debt <= 0L || currentSpinCoins <= 0L)
        {
            ____burningLevel = 0;
            return false;
        }

        BigInteger coins10 = currentSpinCoins * 10;

        // Early exit with a single bit-shift for losing/low spins (matches vanilla threshold >= 2)
        if (coins10 < (debt << 1))
        {
            ____burningLevel = 0;
            return false;
        }

        // Exact vanilla thresholds (SlotMachineScript.BurningLevelSet): 40, 30, 20, 15, 9, 5, 2
        if (coins10 >= debt * 40)
        {
            ____burningLevel = 7;
        }
        else if (coins10 >= debt * 30)
        {
            ____burningLevel = 6;
        }
        else if (coins10 >= debt * 20)
        {
            ____burningLevel = 5;
        }
        else if (coins10 >= debt * 15)
        {
            ____burningLevel = 4;
        }
        else if (coins10 >= debt * 9)
        {
            ____burningLevel = 3;
        }
        else if (coins10 >= debt * 5)
        {
            ____burningLevel = 2;
        }
        else
        {
            ____burningLevel = 1;
        }

        return false;
    }
}
