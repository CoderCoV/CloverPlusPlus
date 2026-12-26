using HarmonyLib;

namespace CloverPlusPlus.Patches;

public static class StoreCapsulePatch
{
    private static readonly PowerupScript[] EmptyStore = new PowerupScript[4];
    private static bool _resetDiscountsInPostfix;

    [HarmonyPatch(typeof(StoreCapsuleScript), nameof(StoreCapsuleScript.Restock))]
    public static class RestockSafetyPatch
    {
        [HarmonyPrefix]
        public static void Prefix(
            ref PowerupScript[] predeterminedPowerups,
            ref bool isLoadingFromFile)
        {
            _resetDiscountsInPostfix = false;

            if (isLoadingFromFile ||
                predeterminedPowerups != null ||
                RunModifierScript.MFunc_StuckInRoutine_IsActive())
            {
                return;
            }

            // The do-while loop in Restock hangs indefinitely only if every item in list_NotBought
            // is forbidden under current conditions. Check upfront instead of lying in PowerupIsForbiddenToRestock.
            var notBought = PowerupScript.list_NotBought;
            if (notBought != null)
            {
                for (int i = 0; i < notBought.Count; i++)
                {
                    PowerupScript p = notBought[i];
                    if (p != null && !StoreCapsuleScript.PowerupIsForbiddenToRestock(
                            p.identifier,
                            considerDeadlineNumberCondition: true,
                            considerEquipOrDrawerCondition: false))
                    {
                        return;
                    }
                }
            }

            // No valid charms left: route through the predetermined empty branch to leave store slots empty cleanly.
            predeterminedPowerups = EmptyStore;
            isLoadingFromFile = true;
            _resetDiscountsInPostfix = true;
        }

        [HarmonyPostfix]
        public static void Postfix()
        {
            if (_resetDiscountsInPostfix)
            {
                _resetDiscountsInPostfix = false;
                GameplayData.StoreTemporaryDiscountReset(refreshStoreText: true);
                GameplayData.StoreTemporaryDiscountPerSlotResetAll(refreshStoreText: true);
            }
        }
    }
}
