using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace CloverPlusPlus;

[BepInPlugin(PLUGIN_GUID, PLUGIN_NAME, PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    public const string PLUGIN_GUID = "com.cloverpit.cloverplusplus";
    public const string PLUGIN_NAME = "CloverPlusPlus";
    public const string PLUGIN_VERSION = "1.0.4";

    internal static new ManualLogSource Logger;

    private void Awake()
    {
        Logger = base.Logger;
        Logger.LogInfo($"Initializing {PLUGIN_NAME} v{PLUGIN_VERSION}...");

        var harmony = new Harmony(PLUGIN_GUID);
        harmony.PatchAll();

        Logger.LogInfo("All patches applied successfully!");
    }
}
