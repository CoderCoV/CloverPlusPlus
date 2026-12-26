using System;
using HarmonyLib;
using Panik;
using UnityEngine;

namespace CloverPlusPlus.Patches;

public static class CryptoSavePatch
{
    private static int CryptoShiftsNumber(string password)
    {
        int num = 8;
        for (int i = 0; i < password.Length; i++)
        {
            num += password[i];
        }
        while (num > 16 || num < 8)
        {
            if (num > 16)
            {
                num -= 16;
            }
            if (num < 8)
            {
                num += 8;
            }
        }
        return num;
    }

    private static char[] GetXorKey(string password)
    {
        int shifts = CryptoShiftsNumber(password);
        char[] passChars = password.ToCharArray();
        int passLen = passChars.Length;
        char[] xorKey = new char[passLen];

        for (int i = 0; i < shifts; i++)
        {
            for (int j = 0; j < passLen; j++)
            {
                int num2 = Mathf.Abs(passChars[j] % passLen);
                int num3 = Mathf.FloorToInt(Mathf.Repeat(j + num2, passLen));
                xorKey[j] = passChars[num3];
                xorKey[j] ^= passChars[j];
            }
        }

        return xorKey;
    }

    [HarmonyPatch(typeof(PlatformDataMaster), nameof(PlatformDataMaster.EncryptCustom))]
    public static class EncryptPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(string data, string password, ref string __result)
        {
            if (string.IsNullOrEmpty(data))
            {
                __result = "";
                return false;
            }
            if (string.IsNullOrEmpty(password))
            {
                __result = "";
                return false;
            }

            char[] xorKey = GetXorKey(password);
            int keyLen = xorKey.Length;
            int length = data.Length;

            char[] buffer = new char[length];
            for (int k = 0; k < length; k++)
            {
                buffer[k] = (char)(data[k] ^ xorKey[k % keyLen]);
            }

            __result = new string(buffer);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlatformDataMaster), nameof(PlatformDataMaster.DecryptCustom))]
    public static class DecryptPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(string cryptedData, string password, ref string __result)
        {
            if (string.IsNullOrEmpty(cryptedData))
            {
                __result = "";
                return false;
            }
            if (string.IsNullOrEmpty(password))
            {
                __result = "";
                return false;
            }

            char[] xorKey = GetXorKey(password);
            int keyLen = xorKey.Length;
            int length = cryptedData.Length;

            char[] buffer = new char[length];
            for (int j = 0; j < length; j++)
            {
                buffer[j] = (char)(cryptedData[j] ^ xorKey[j % keyLen]);
            }

            __result = new string(buffer);
            return false;
        }
    }
}
