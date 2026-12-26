using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using CloverPlusPlus.Helpers;
using HarmonyLib;

namespace CloverPlusPlus.Patches;

[HarmonyPatch(typeof(ClassExtensions), nameof(ClassExtensions.ToStringSmart), typeof(BigInteger))]
public static class ToStringSmartPatch
{
    private struct CacheEntry
    {
        public int Sign;
        public uint[] BitsRef;
        public string Value;
    }

    private const int CacheSize = 512;
    private const int CacheMask = CacheSize - 1;
    private const double Log10Of2 = 0.30102999566398119521373889472449;

    internal static readonly AccessTools.StructFieldRef<BigInteger, int> SignRef = BigIntHelper.SignRef;

    internal static readonly AccessTools.StructFieldRef<BigInteger, uint[]> BitsRef = BigIntHelper.BitsRef;

    private static readonly CacheEntry[] Cache = new CacheEntry[CacheSize];

    [HarmonyPrefix]
    public static bool Prefix(BigInteger n, ref string __result)
    {
        int sign = SignRef(ref n);
        uint[] bits = BitsRef(ref n);

        // Small integers stored inline in _sign (int.MinValue .. int.MaxValue, always <= 10 digits)
        if (bits == null)
        {
            __result = ((long)sign).ToString("n0");
            return false;
        }

        // O(1) identity-based cache lookup: avoids BigInteger.GetHashCode() and Equals() scanning mega-arrays
        int slot = (RuntimeHelpers.GetHashCode(bits) ^ sign) & CacheMask;
        ref CacheEntry entry = ref Cache[slot];
        if (entry.Value != null && entry.Sign == sign && ReferenceEquals(entry.BitsRef, bits))
        {
            __result = entry.Value;
            return false;
        }

        string formatted;
        if (bits.Length <= 2)
        {
            ulong mag = bits.Length == 1 ? bits[0] : (((ulong)bits[1] << 32) | bits[0]);
            if (mag <= 999999999999UL)
            {
                long smallVal = sign < 0 ? -(long)mag : (long)mag;
                formatted = smallVal.ToString("n0");
            }
            else
            {
                formatted = n.ToString("E4");
            }
        }
        else if (bits.Length <= 4)
        {
            // Up to 128 bits (~38 decimal digits): native ToString("E4") is fast and exact
            formatted = n.ToString("E4");
        }
        else
        {
            formatted = FastScientificFromBits(sign < 0, bits);
        }

        entry.Sign = sign;
        entry.BitsRef = bits;
        entry.Value = formatted;
        __result = formatted;
        return false;
    }

    public static string FastScientific(BigInteger n)
    {
        int sign = SignRef(ref n);
        uint[] bits = BitsRef(ref n);
        if (bits == null || bits.Length <= 4)
        {
            return n.ToString("E4");
        }

        return FastScientificFromBits(sign < 0, bits);
    }

    private static string FastScientificFromBits(bool isNegative, uint[] bits)
    {
        int high = bits.Length - 1;
        while (high > 0 && bits[high] == 0)
        {
            high--;
        }

        if (high < 2)
        {
            ulong mag = high == 0 ? bits[0] : (((ulong)bits[1] << 32) | bits[0]);
            double val = isNegative ? -(double)mag : (double)mag;
            return val.ToString("E4");
        }

        uint top = bits[high];
        int topBits = 0;
        for (uint t = top; t > 0; t >>= 1)
        {
            topBits++;
        }

        int totalBits = high * 32 + topBits;
        return BigIntHelper.FormatTop3LimbsScientific(isNegative, top, bits[high - 1], bits[high - 2], totalBits);
    }
}
