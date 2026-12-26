using HarmonyLib;
using Panik;
using TwitchSDK;
using TwitchSDK.Interop;
using UnityEngine;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(TwitchMaster), nameof(TwitchMaster.UpdateAuthState))]
public static class TwitchMasterPatch
{
    private static readonly AccessTools.FieldRef<TwitchMaster, GameTask<AuthState>> CurAuthStateRef =
        AccessTools.FieldRefAccess<TwitchMaster, GameTask<AuthState>>("curAuthState");

    private static readonly AccessTools.FieldRef<TwitchMaster, GameTask<AuthenticationInfo>> AuthInfoTaskRef =
        AccessTools.FieldRefAccess<TwitchMaster, GameTask<AuthenticationInfo>>("AuthInfoTask");

    private static readonly AccessTools.FieldRef<TwitchMaster, bool> UrlOpenedRef =
        AccessTools.FieldRefAccess<TwitchMaster, bool>("urlOpened");

    private static readonly AccessTools.FieldRef<TwitchMaster, string> TwitchMenuStringRef =
        AccessTools.FieldRefAccess<TwitchMaster, string>("twitchMenuString");

    [HarmonyPrefix]
    public static bool Prefix(TwitchMaster __instance)
    {
        if (!TwitchMaster.IsTwitchSupported())
        {
            return false;
        }

        try
        {
            ref var curAuthState = ref CurAuthStateRef(__instance);
            ref var authInfoTask = ref AuthInfoTaskRef(__instance);
            ref bool urlOpened = ref UrlOpenedRef(__instance);
            ref string twitchMenuString = ref TwitchMenuStringRef(__instance);

            // If user has not requested auth and is not waiting for code or logged in, do nothing
            if (authInfoTask == null && curAuthState == null)
            {
                return false;
            }

            curAuthState = Twitch.API.GetAuthState();
            if (curAuthState == null)
            {
                return false;
            }

            var status = curAuthState.MaybeResult.Status;

            if (status == AuthStatus.LoggedIn)
            {
                string text = "";
                GameTask<UserInfo> myUserInfo = Twitch.API.GetMyUserInfo();
                UserInfo userInfo = myUserInfo?.MaybeResult;
                if (userInfo != null)
                {
                    text = userInfo.DisplayName;
                }
                twitchMenuString = Translation.Get("MENU_OPTION_SETTINGS_TWITCH_MODE_NAME") + text;
                if (MainMenuScript.IsEnabled())
                {
                    MainMenuScript.instance.OptionsUpdate();
                }
            }
            // CRITICAL FIX: Do NOT call GetAuthInformation() and LogoutTwitch() when LoggedOut!
            // In vanilla, this was an infinite loop spamming token requests every 0.5s.
            // When logged out, simply stay idle until the player explicitly clicks connect in settings.

            if (status == AuthStatus.WaitingForCode && authInfoTask != null)
            {
                AuthenticationInfo maybeResult = authInfoTask.MaybeResult;
                if (maybeResult != null && !urlOpened)
                {
                    Application.OpenURL(maybeResult.Uri);
                    urlOpened = true;
                    if (MainMenuScript.IsEnabled())
                    {
                        MainMenuScript.instance.OptionsUpdate();
                    }
                }
            }
        }
        catch (System.Exception)
        {
        }

        return false;
    }
}
