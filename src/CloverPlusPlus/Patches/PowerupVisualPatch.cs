using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

public static class PowerupVisualPatch
{
    private static readonly Color ColorGrayedOut = new Color(0.75f, 0.75f, 0.75f, 1f);

    private static readonly AccessTools.FieldRef<PowerupScript, MeshRenderer> MeshRendererRef =
        AccessTools.FieldRefAccess<PowerupScript, MeshRenderer>("meshRenderer");

    private static readonly AccessTools.FieldRef<PowerupScript, SkinnedMeshRenderer> SkinnedMeshRendererRef =
        AccessTools.FieldRefAccess<PowerupScript, SkinnedMeshRenderer>("skinnedMeshRenderer");

    private static readonly AccessTools.FieldRef<PowerupScript, Material> MaterialDefaultRef =
        AccessTools.FieldRefAccess<PowerupScript, Material>("materialDefault");

    private static readonly AccessTools.FieldRef<PowerupScript, bool> SacredPropertyAppliedRef =
        AccessTools.FieldRefAccess<PowerupScript, bool>("sacredPropertyApplied");

    private static void ApplyDefaultColorIfNeeded(PowerupScript.Identifier id, MeshRenderer mr, SkinnedMeshRenderer smr)
    {
        Color targetColor = PowerupScript.IsUnlocked(id)
            ? Color.white
            : (Data.GameData.IsPowerupSecret(id) ? Color.black : ColorGrayedOut);

        if (mr != null)
        {
            Material mat = mr.sharedMaterial;
            if (mat != null && mat.color != targetColor)
            {
                mat.color = targetColor;
            }
        }

        if (smr != null)
        {
            Material mat = smr.sharedMaterial;
            if (mat != null && mat.color != targetColor)
            {
                mat.color = targetColor;
            }
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.MaterialRefresh))]
    public static class MaterialRefreshPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(PowerupScript __instance)
        {
            if (__instance == null)
            {
                return true;
            }

            Material defaultMat = MaterialDefaultRef(__instance);
            PowerupScript.Modifier modifier = GameplayData.Powerup_Modifier_Get(__instance.identifier);

            if (!SacredPropertyAppliedRef(__instance))
            {
                SacredPropertyAppliedRef(__instance) = true;
                if (defaultMat != null)
                {
                    defaultMat.SetFloat("_Sacred", __instance.archetype == PowerupScript.Archetype.sacred ? 1f : 0f);
                }
            }

            Material targetMat = defaultMat;
            if (modifier != PowerupScript.Modifier.none && Util.AngleSin(Tick.PassedTimePausable * 360f) < 0.8f)
            {
                targetMat = __instance.MaterialModifier_Get(modifier);
            }

            bool showEffects = !__instance.MeshIsStolen() &&
                               !TerminalScript.IsLoggedIn() &&
                               !PowerupTriggerAnimController.HasAnimations();
            __instance.ApplyModifierEffects(showEffects ? modifier : PowerupScript.Modifier.none);

            MeshRenderer mr = MeshRendererRef(__instance);
            SkinnedMeshRenderer smr = SkinnedMeshRendererRef(__instance);

            if (mr != null && mr.sharedMaterial != targetMat)
            {
                mr.sharedMaterial = targetMat;
            }
            if (smr != null && smr.sharedMaterial != targetMat)
            {
                smr.sharedMaterial = targetMat;
            }

            if (modifier == PowerupScript.Modifier.none)
            {
                ApplyDefaultColorIfNeeded(__instance.identifier, mr, smr);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(PowerupScript), nameof(PowerupScript.MaterialColorReset))]
    public static class MaterialColorResetPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(PowerupScript __instance)
        {
            if (__instance == null)
            {
                return true;
            }

            if (GameplayData.Powerup_Modifier_Get(__instance.identifier) != PowerupScript.Modifier.none)
            {
                return false;
            }

            ApplyDefaultColorIfNeeded(
                __instance.identifier,
                MeshRendererRef(__instance),
                SkinnedMeshRendererRef(__instance));
            return false;
        }
    }
}
