using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(DiegeticMenuElement), "IsMouseOver")]
public static class DiegeticMenuRaycastPatch
{
    private static readonly AccessTools.FieldRef<DiegeticMenuElement, Camera> GameCameraRef =
        AccessTools.FieldRefAccess<DiegeticMenuElement, Camera>("gameCamera");

    private static readonly AccessTools.FieldRef<DiegeticMenuElement, float> MinDistanceRef =
        AccessTools.FieldRefAccess<DiegeticMenuElement, float>("minimumMouseDistance");

    private static readonly AccessTools.FieldRef<DiegeticMenuElement, DiegeticMenuController> ControllerRef =
        AccessTools.FieldRefAccess<DiegeticMenuElement, DiegeticMenuController>("myController");

    private static int _lastRaycastFrame = -1;
    private static DiegeticMenuElement _closestHoveredElement;
    private static float _closestDistance = float.MaxValue;
    private static readonly RaycastHit[] SharedHits = new RaycastHit[16];

    [HarmonyPrefix]
    public static bool Prefix(DiegeticMenuElement __instance, ref bool __result)
    {
        if (__instance == null || !__instance.enabled)
        {
            __result = false;
            return false;
        }

        // Cache the raycast result once per frame across all menu buttons
        if (Time.frameCount != _lastRaycastFrame)
        {
            _lastRaycastFrame = Time.frameCount;
            _closestHoveredElement = null;
            _closestDistance = float.MaxValue;

            bool isCursorVisible = VirtualCursors.IsCursorVisible(0);
            if (!isCursorVisible && !AimCrossScript.IsEnabled())
            {
                __result = false;
                return false;
            }

            Camera cam = GameCameraRef(__instance);
            if (cam == null)
            {
                if (CameraGame.list != null && CameraGame.list.Count > 0 && CameraGame.list[0] != null)
                {
                    cam = CameraGame.list[0].myCamera;
                }
            }

            if (cam == null)
            {
                __result = false;
                return false;
            }

            Vector2 cursorViewport = new Vector2(0.5f, 0.5f);
            if (isCursorVisible)
            {
                Vector2 resolution = new Vector2(cam.pixelWidth, cam.pixelHeight);
                cursorViewport = VirtualCursors.CursorPositionNormalizedCenteredGet_ReferenceResolution(0, resolution);
                cursorViewport.x += 0.5f;
                cursorViewport.y += 0.5f;
            }

            Ray ray = cam.ViewportPointToRay(new Vector3(cursorViewport.x, cursorViewport.y, 0f));
            int hitCount = Physics.RaycastNonAlloc(ray, SharedHits, 100f);

            var activeMenu = DiegeticMenuController.ActiveMenu;
            for (int i = 0; i < hitCount; i++)
            {
                var col = SharedHits[i].collider;
                if (col == null)
                {
                    continue;
                }

                var element = col.GetComponent<DiegeticMenuElement>();
                if (element == null || ControllerRef(element) != activeMenu || !element.enabled)
                {
                    continue;
                }

                if (SharedHits[i].distance < _closestDistance)
                {
                    _closestDistance = SharedHits[i].distance;
                    _closestHoveredElement = element;
                }
            }
        }

        float maxAllowedDistance = MinDistanceRef(__instance);
        __result = (__instance == _closestHoveredElement) && (_closestDistance <= maxAllowedDistance);
        return false;
    }
}
