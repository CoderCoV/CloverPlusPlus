using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(CameraController), "Update")]
public static class CameraStabilityPatch
{
    [HarmonyPrefix]
    public static void Prefix(CameraController __instance, ref float ___lerpSpeedMultiplier)
    {
        if (__instance == null)
        {
            return;
        }

        // When transitionSpeed is high (e.g. 4x), 'num = Tick.Time * 10f * lerpSpeedMultiplier'
        // can exceed 1.0 during frame drops, causing the linear Euler step to overshoot and diverge exponentially.
        // Capping lerpSpeedMultiplier ensures num <= 0.95f at all times.
        float stepFactor = Tick.Time * 10f;
        if (stepFactor > 0.0001f)
        {
            float maxSafeMultiplier = 0.95f / stepFactor;
            if (___lerpSpeedMultiplier > maxSafeMultiplier)
            {
                ___lerpSpeedMultiplier = maxSafeMultiplier;
            }
        }
    }

    [HarmonyPostfix]
    public static void Postfix(
        CameraController __instance, 
        Transform ___targetTransform, 
        CameraGame ___myCamera, 
        ref float ___positionDifferenceMagnitude)
    {
        if (__instance == null || ___targetTransform == null || ___myCamera == null)
        {
            return;
        }

        Vector3 target = ___targetTransform.position;
        Vector3 camPos = ___myCamera.transform.position;

        // Failsafe: if camera somehow drifted far away (room is ~5m across), recover immediately
        if (float.IsNaN(camPos.x) || float.IsInfinity(camPos.x) || (camPos - target).sqrMagnitude > 100f)
        {
            ___myCamera.transform.position = target;
            ___positionDifferenceMagnitude = 0f;
        }
    }
}

[HarmonyPatch(typeof(CameraGame), "Awake")]
public static class CameraGameDeltaTimePatch
{
    [HarmonyPrefix]
    public static void Prefix()
    {
        // Cap frame delta spikes (e.g. during autosaves or GC pauses) so animations and camera lerps stay bounded
        if (Time.maximumDeltaTime > 0.05f)
        {
            Time.maximumDeltaTime = 0.05f;
        }
    }
}
