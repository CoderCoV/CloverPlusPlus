using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace CloverPlusPlus.Helpers;

internal static class BigIntHelper
{
    internal const double Log10Of2 = 0.30102999566398119521373889472449;

    public static readonly AccessTools.StructFieldRef<BigInteger, int> SignRef =
        AccessTools.StructFieldRefAccess<BigInteger, int>("_sign");

    public static readonly AccessTools.StructFieldRef<BigInteger, uint[]> BitsRef =
        AccessTools.StructFieldRefAccess<BigInteger, uint[]>("_bits");

    private struct EqualPairEntry
    {
        public int Sign;
        public uint[] Bits1;
        public uint[] Bits2;
    }

    private const int EqualCacheSize = 8;
    private const int EqualCacheMask = EqualCacheSize - 1;
    private static readonly EqualPairEntry[] EqualCache = new EqualPairEntry[EqualCacheSize];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ReadIdentity(ref BigInteger value, out int sign, out uint[] bits)
    {
        sign = SignRef(ref value);
        bits = BitsRef(ref value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool SameIdentity(int signA, uint[] bitsA, int signB, uint[] bitsB)
    {
        return signA == signB && ReferenceEquals(bitsA, bitsB);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static BigInteger MakeCanonicalDirect(bool negative, uint[] canonicalBits)
    {
        BigInteger result = default;
        SignRef(ref result) = negative ? -1 : 1;
        BitsRef(ref result) = canonicalBits;
        return result;
    }

    public static bool FastEquals(BigInteger a, BigInteger b)
    {
        int sA = SignRef(ref a);
        uint[] bA = BitsRef(ref a);
        int sB = SignRef(ref b);
        uint[] bB = BitsRef(ref b);

        if (sA == sB && ReferenceEquals(bA, bB))
        {
            return true;
        }

        if (bA == null && bB == null)
        {
            return sA == sB;
        }

        if (bA != null && bB != null && sA == sB)
        {
            int slot = (RuntimeHelpers.GetHashCode(bA) ^ RuntimeHelpers.GetHashCode(bB)) & EqualCacheMask;
            ref EqualPairEntry cached = ref EqualCache[slot];
            if (cached.Bits1 != null &&
                cached.Sign == sA &&
                ((ReferenceEquals(cached.Bits1, bA) && ReferenceEquals(cached.Bits2, bB)) ||
                 (ReferenceEquals(cached.Bits1, bB) && ReferenceEquals(cached.Bits2, bA))))
            {
                return true;
            }
        }

        bool equal = FastCompareCore(sA, bA, sB, bB) == 0;
        if (equal && bA != null && bB != null)
        {
            int slot = (RuntimeHelpers.GetHashCode(bA) ^ RuntimeHelpers.GetHashCode(bB)) & EqualCacheMask;
            EqualCache[slot] = new EqualPairEntry
            {
                Sign = sA,
                Bits1 = bA,
                Bits2 = bB
            };
        }

        return equal;
    }

    public static bool FastNotEqual(BigInteger a, BigInteger b)
    {
        return !FastEquals(a, b);
    }

    public static bool FastLessThan(BigInteger a, BigInteger b)
    {
        return FastCompare(a, b) < 0;
    }

    public static bool FastGreaterThan(BigInteger a, BigInteger b)
    {
        return FastCompare(a, b) > 0;
    }

    /// <summary>
    /// Equivalent to val &gt;= (debt - deposit) without allocating (debt - deposit).
    /// </summary>
    public static bool IsGreaterOrEqualDiff(BigInteger val, BigInteger debt, BigInteger deposit)
    {
        if (val.Sign >= 0 && deposit.Sign >= 0 && debt.Sign >= 0)
        {
            return CompareSum(val, deposit, debt) >= 0;
        }
        return FastCompare(val, FastSubtract(debt, deposit)) >= 0;
    }

    /// <summary>
    /// Equivalent to (coins - cost) &lt; maxCost without allocating (coins - cost).
    /// </summary>
    public static bool IsDiffLessThan(BigInteger coins, BigInteger cost, BigInteger maxCost)
    {
        if (coins.Sign >= 0 && cost.Sign >= 0 && maxCost.Sign >= 0)
        {
            return CompareSum(cost, maxCost, coins) > 0;
        }
        return FastCompare(FastSubtract(coins, cost), maxCost) < 0;
    }

    public static int FastCompare(BigInteger a, BigInteger b)
    {
        int sA = SignRef(ref a);
        uint[] bA = BitsRef(ref a);
        int sB = SignRef(ref b);
        uint[] bB = BitsRef(ref b);

        if (sA == sB && ReferenceEquals(bA, bB))
        {
            return 0;
        }

        if (bA == null && bB == null)
        {
            return sA < sB ? -1 : (sA > sB ? 1 : 0);
        }

        if (bA != null && bB != null && sA == sB)
        {
            int slot = (RuntimeHelpers.GetHashCode(bA) ^ RuntimeHelpers.GetHashCode(bB)) & EqualCacheMask;
            ref EqualPairEntry cached = ref EqualCache[slot];
            if (cached.Bits1 != null &&
                cached.Sign == sA &&
                ((ReferenceEquals(cached.Bits1, bA) && ReferenceEquals(cached.Bits2, bB)) ||
                 (ReferenceEquals(cached.Bits1, bB) && ReferenceEquals(cached.Bits2, bA))))
            {
                return 0;
            }
        }

        return FastCompareCore(sA, bA, sB, bB);
    }

    /// <summary>
    /// Compares (a + b) against c with zero heap allocations.
    /// Returns -1 if a + b &lt; c, 0 if equal, +1 if a + b &gt; c.
    /// </summary>
    public static int CompareSum(BigInteger a, BigInteger b, BigInteger c)
    {
        int sA = SignRef(ref a);
        int sB = SignRef(ref b);
        int sC = SignRef(ref c);
        if (sA < 0 || sB < 0 || sC < 0)
        {
            return FastCompare(FastAdd(a, b), c);
        }

        uint[] bA = BitsRef(ref a);
        uint[] bB = BitsRef(ref b);
        uint[] bC = BitsRef(ref c);

        int lenA = GetEffectiveLength(sA, bA);
        int lenB = GetEffectiveLength(sB, bB);
        int lenC = GetEffectiveLength(sC, bC);

        if (lenA == 0)
        {
            return lenB == 0 ? (lenC == 0 ? 0 : -1) : FastCompareCore(sB, bB, sC, bC);
        }
        if (lenB == 0)
        {
            return FastCompareCore(sA, bA, sC, bC);
        }
        if (lenC == 0)
        {
            return 1;
        }

        uint topA = bA != null ? bA[lenA - 1] : (uint)sA;
        uint topB = bB != null ? bB[lenB - 1] : (uint)sB;
        uint topC = bC != null ? bC[lenC - 1] : (uint)sC;

        int blA = (lenA - 1) * 32 + BitLen32(topA);
        int blB = (lenB - 1) * 32 + BitLen32(topB);
        int blC = (lenC - 1) * 32 + BitLen32(topC);
        int maxAB = blA >= blB ? blA : blB;

        if (blC > maxAB + 1)
        {
            return -1;
        }
        if (blC < maxAB)
        {
            return 1;
        }

        int i = lenA >= lenB ? lenA : lenB;
        if (lenC > i) i = lenC;
        i--;

        long diff = 0;
        uint inlineA = (uint)sA;
        uint inlineB = (uint)sB;
        uint inlineC = (uint)sC;

        for (; i >= 0; i--)
        {
            uint lA = i < lenA ? (bA != null ? bA[i] : inlineA) : 0u;
            uint lB = i < lenB ? (bB != null ? bB[i] : inlineB) : 0u;
            uint lC = i < lenC ? (bC != null ? bC[i] : inlineC) : 0u;
            diff = (diff << 32) + (long)lA + (long)lB - (long)lC;
            if (diff >= 1L)
            {
                return 1;
            }
            if (diff <= -2L)
            {
                return -1;
            }
        }

        return diff == 0L ? 0 : (diff < 0L ? -1 : 1);
    }

    /// <summary>
    /// Exact single-allocation BigInteger addition (avoids Mono's BigInteger(uint[], bool) second array + Array.Copy).
    /// </summary>
    public static BigInteger FastAdd(BigInteger a, BigInteger b)
    {
        int sA = SignRef(ref a);
        uint[] bA = BitsRef(ref a);
        int lenA = GetEffectiveLength(sA, bA);
        if (lenA == 0)
        {
            return b;
        }

        int sB = SignRef(ref b);
        uint[] bB = BitsRef(ref b);
        int lenB = GetEffectiveLength(sB, bB);
        if (lenB == 0)
        {
            return a;
        }

        if (lenA <= 4 && lenB <= 4)
        {
            return a + b;
        }

        bool negA = sA < 0;
        bool negB = sB < 0;

        if (negA == negB)
        {
            if (lenA >= lenB)
            {
                uint inlineB = bB == null ? AbsInline(sB) : 0u;
                return AddMagnitudesDirect(bA, lenA, bB, lenB, inlineB, negA);
            }
            else
            {
                uint inlineA = bA == null ? AbsInline(sA) : 0u;
                return AddMagnitudesDirect(bB, lenB, bA, lenA, inlineA, negA);
            }
        }

        int magCmp = CompareMagnitudes(sA, bA, lenA, sB, bB, lenB);
        if (magCmp == 0)
        {
            return BigInteger.Zero;
        }

        if (magCmp > 0)
        {
            uint inlineB = bB == null ? AbsInline(sB) : 0u;
            return SubMagnitudesDirect(bA, lenA, bB, lenB, inlineB, negA);
        }
        else
        {
            uint inlineA = bA == null ? AbsInline(sA) : 0u;
            return SubMagnitudesDirect(bB, lenB, bA, lenA, inlineA, negB);
        }
    }

    public static BigInteger FastSubtract(BigInteger a, BigInteger b)
    {
        return FastAdd(a, -b);
    }

    /// <summary>
    /// Exact single-allocation (deposit * rate) / 100 for rate &gt;= 0.
    /// </summary>
    public static unsafe BigInteger FastMulDiv100(BigInteger deposit, int rate)
    {
        if (rate == 0 || deposit.IsZero)
        {
            return BigInteger.Zero;
        }
        if (rate == 100)
        {
            return deposit;
        }
        if (rate < 0)
        {
            return deposit * rate / 100;
        }

        int sD = SignRef(ref deposit);
        uint[] bD = BitsRef(ref deposit);
        if (bD == null || bD.Length <= 4)
        {
            return deposit * rate / 100;
        }

        int len = GetEffectiveLength(sD, bD);
        if (len <= 4)
        {
            return deposit * rate / 100;
        }

        int allocLen = rate > 100 ? len + 1 : len;
        uint[] buf = new uint[allocLen];
        fixed (uint* pD = bD)
        fixed (uint* pBuf = buf)
        {
            ulong carry = 0;
            uint r = (uint)rate;
            for (int i = 0; i < len; i++)
            {
                ulong prod = (ulong)pD[i] * r + carry;
                pBuf[i] = (uint)prod;
                carry = prod >> 32;
            }

            ulong rem;
            if (rate > 100)
            {
                pBuf[len] = (uint)(carry / 100UL);
                rem = carry % 100UL;
            }
            else
            {
                rem = carry;
            }

            for (int i = len - 1; i >= 0; i--)
            {
                ulong cur = (rem << 32) | pBuf[i];
                pBuf[i] = (uint)(cur / 100UL);
                rem = cur % 100UL;
            }
        }

        int actual = allocLen;
        while (actual > 0 && buf[actual - 1] == 0u)
        {
            actual--;
        }

        if (actual == 0)
        {
            return BigInteger.Zero;
        }
        if (actual == 1)
        {
            ulong val = buf[0];
            return sD < 0 ? -(BigInteger)val : (BigInteger)val;
        }
        if (actual != allocLen)
        {
            Array.Resize(ref buf, actual);
        }

        return MakeCanonicalDirect(sD < 0, buf);
    }

    /// <summary>
    /// Formats |a - b| using ClassExtensions.ToStringSmart semantics with zero BigInteger LOH allocations.
    /// </summary>
    public static string FormatAbsDiffSmart(BigInteger a, BigInteger b)
    {
        int sA = SignRef(ref a);
        int sB = SignRef(ref b);
        if (sA < 0 || sB < 0)
        {
            BigInteger diff = FastSubtract(a, b);
            return (diff.Sign < 0 ? -diff : diff).ToStringSmart();
        }

        uint[] bA = BitsRef(ref a);
        uint[] bB = BitsRef(ref b);
        int lenA = GetEffectiveLength(sA, bA);
        int lenB = GetEffectiveLength(sB, bB);

        int cmp = CompareMagnitudes(sA, bA, lenA, sB, bB, lenB);
        if (cmp == 0)
        {
            return "0";
        }

        uint[] hiBits; int hiLen; uint hiInl;
        uint[] loBits; int loLen; uint loInl;
        if (cmp > 0)
        {
            hiBits = bA; hiLen = lenA; hiInl = bA == null ? AbsInline(sA) : 0u;
            loBits = bB; loLen = lenB; loInl = bB == null ? AbsInline(sB) : 0u;
        }
        else
        {
            hiBits = bB; hiLen = lenB; hiInl = bB == null ? AbsInline(sB) : 0u;
            loBits = bA; loLen = lenA; loInl = bA == null ? AbsInline(sA) : 0u;
        }

        if (hiLen <= 4)
        {
            BigInteger smallHi = hiBits == null ? (BigInteger)hiInl : MakeCanonicalSlice(hiBits, hiLen);
            BigInteger smallLo = loBits == null ? (BigInteger)loInl : MakeCanonicalSlice(loBits, loLen);
            return (smallHi - smallLo).ToStringSmart();
        }

        // Find highest differing limb
        int k = hiLen - 1;
        while (k >= 0)
        {
            uint hv = k < hiLen ? (hiBits != null ? hiBits[k] : hiInl) : 0u;
            uint lv = k < loLen ? (loBits != null ? loBits[k] : loInl) : 0u;
            if (hv != lv)
            {
                break;
            }
            k--;
        }

        if (k < 0)
        {
            return "0";
        }

        // Top-down borrow-aware walk to first non-zero result limb
        uint topLimb = 0;
        while (k >= 0)
        {
            uint hv = k < hiLen ? (hiBits != null ? hiBits[k] : hiInl) : 0u;
            uint lv = k < loLen ? (loBits != null ? loBits[k] : loInl) : 0u;
            long borrow = HasBorrowBelow(hiBits, hiLen, hiInl, loBits, loLen, loInl, k) ? 1L : 0L;
            uint d = unchecked((uint)((long)hv - (long)lv - borrow));
            if (d != 0u)
            {
                topLimb = d;
                break;
            }
            k--;
        }

        if (k < 0)
        {
            return "0";
        }

        if (k == 0)
        {
            return ((long)topLimb).ToString("n0");
        }

        if (k == 1)
        {
            uint h0 = hiBits != null ? hiBits[0] : hiInl;
            uint l0 = loLen > 0 ? (loBits != null ? loBits[0] : loInl) : 0u;
            uint r0 = unchecked(h0 - l0);
            ulong val = ((ulong)topLimb << 32) | r0;
            return val <= 999999999999UL ? ((long)val).ToString("n0") : ((BigInteger)val).ToString("E4");
        }

        uint h1 = hiBits != null ? hiBits[k - 1] : hiInl;
        uint l1 = (k - 1) < loLen ? (loBits != null ? loBits[k - 1] : loInl) : 0u;
        long b1 = HasBorrowBelow(hiBits, hiLen, hiInl, loBits, loLen, loInl, k - 1) ? 1L : 0L;
        uint midLimb = unchecked((uint)((long)h1 - (long)l1 - b1));

        uint h2 = hiBits != null ? hiBits[k - 2] : hiInl;
        uint l2 = (k - 2) < loLen ? (loBits != null ? loBits[k - 2] : loInl) : 0u;
        long b2 = HasBorrowBelow(hiBits, hiLen, hiInl, loBits, loLen, loInl, k - 2) ? 1L : 0L;
        uint lowLimb = unchecked((uint)((long)h2 - (long)l2 - b2));

        int totalBits = k * 32 + BitLen32(topLimb);
        return FormatTop3LimbsScientific(false, topLimb, midLimb, lowLimb, totalBits);
    }

    /// <summary>
    /// Formats (deposit * rate / 100) using ToStringSmart semantics with zero BigInteger allocations for large deposits.
    /// </summary>
    public static string FormatMulDiv100Smart(BigInteger deposit, int rate)
    {
        if (rate == 0 || deposit.IsZero)
        {
            return "0";
        }
        if (rate < 0)
        {
            return (deposit * rate / 100).ToStringSmart();
        }
        if (rate == 100)
        {
            return deposit.ToStringSmart();
        }

        int sD = SignRef(ref deposit);
        uint[] bD = BitsRef(ref deposit);
        if (bD == null || bD.Length <= 4)
        {
            return (deposit * rate / 100).ToStringSmart();
        }

        int len = GetEffectiveLength(sD, bD);
        if (len <= 4)
        {
            return (deposit * rate / 100).ToStringSmart();
        }

        int high = len - 1;
        uint top = bD[high];
        uint mid = bD[high - 1];
        uint low = bD[high - 2];
        int totalBits = high * 32 + BitLen32(top);
        double ratioLog10 = Math.Log10((double)rate / 100.0);

        return FormatTop3LimbsScientific(sD < 0, top, mid, low, totalBits, ratioLog10);
    }

    public static bool TryGetAbsDiffInt64(BigInteger a, BigInteger b, out long absDiff)
    {
        int sA = SignRef(ref a);
        int sB = SignRef(ref b);
        if (sA < 0 || sB < 0)
        {
            BigInteger d = FastSubtract(a, b);
            if (d.Sign < 0) d = -d;
            if (d <= long.MaxValue)
            {
                absDiff = (long)d;
                return true;
            }
            absDiff = 0;
            return false;
        }

        uint[] bA = BitsRef(ref a);
        uint[] bB = BitsRef(ref b);
        int lenA = GetEffectiveLength(sA, bA);
        int lenB = GetEffectiveLength(sB, bB);

        int cmp = CompareMagnitudes(sA, bA, lenA, sB, bB, lenB);
        if (cmp == 0)
        {
            absDiff = 0;
            return true;
        }

        uint[] hiBits; int hiLen; uint hiInl;
        uint[] loBits; int loLen; uint loInl;
        if (cmp > 0)
        {
            hiBits = bA; hiLen = lenA; hiInl = bA == null ? AbsInline(sA) : 0u;
            loBits = bB; loLen = lenB; loInl = bB == null ? AbsInline(sB) : 0u;
        }
        else
        {
            hiBits = bB; hiLen = lenB; hiInl = bB == null ? AbsInline(sB) : 0u;
            loBits = bA; loLen = lenA; loInl = bA == null ? AbsInline(sA) : 0u;
        }

        int k = hiLen - 1;
        while (k >= 0)
        {
            uint hv = hiBits != null ? hiBits[k] : hiInl;
            uint lv = k < loLen ? (loBits != null ? loBits[k] : loInl) : 0u;
            if (hv != lv)
            {
                break;
            }
            k--;
        }

        // If difference is at limb >= 3 (or limb 2 with difference >= 2), |a - b| definitely exceeds long.MaxValue
        if (k > 2)
        {
            uint hv = hiBits != null ? hiBits[k] : hiInl;
            uint lv = k < loLen ? (loBits != null ? loBits[k] : loInl) : 0u;
            if (hv - lv >= 2u)
            {
                absDiff = 0;
                return false;
            }
            // Rare ripple-carry edge: walk down while exact limb diff == 0
            while (k > 1)
            {
                uint hk = hiBits != null ? hiBits[k] : hiInl;
                uint lk = k < loLen ? (loBits != null ? loBits[k] : loInl) : 0u;
                long br = HasBorrowBelow(hiBits, hiLen, hiInl, loBits, loLen, loInl, k) ? 1L : 0L;
                uint dk = unchecked((uint)((long)hk - (long)lk - br));
                if (dk != 0u)
                {
                    absDiff = 0;
                    return false;
                }
                k--;
            }
        }

        if (k == 2)
        {
            uint h2 = hiBits != null ? hiBits[2] : hiInl;
            uint l2 = 2 < loLen ? (loBits != null ? loBits[2] : loInl) : 0u;
            long b2 = HasBorrowBelow(hiBits, hiLen, hiInl, loBits, loLen, loInl, 2) ? 1L : 0L;
            if (unchecked((uint)((long)h2 - (long)l2 - b2)) != 0u)
            {
                absDiff = 0;
                return false;
            }
        }

        ulong hi64 = ((hiLen > 1 ? (ulong)hiBits[1] : 0UL) << 32) | (hiBits != null ? hiBits[0] : hiInl);
        ulong lo64 = ((loLen > 1 ? (ulong)loBits[1] : 0UL) << 32) | (loLen > 0 ? (loBits != null ? loBits[0] : loInl) : 0u);
        ulong d64 = unchecked(hi64 - lo64);
        if (d64 > long.MaxValue)
        {
            absDiff = 0;
            return false;
        }
        absDiff = (long)d64;
        return true;
    }

    public static string FormatTop3LimbsScientific(
        bool isNegative,
        uint top,
        uint mid,
        uint low,
        int totalBits,
        double extraLog10 = 0.0)
    {
        int topBits = BitLen32(top);
        int shift = 32 - topBits;
        ulong hi64 = ((ulong)top << 32) | mid;
        ulong top64 = shift == 0 ? hi64 : ((hi64 << shift) | (low >> topBits));

        double log10 = Math.Log10(top64) + (totalBits - 64) * Log10Of2 + extraLog10;
        int exp = (int)Math.Floor(log10);
        double mantissa = Math.Pow(10.0, log10 - exp);

        if (mantissa >= 9.99995)
        {
            mantissa /= 10.0;
            exp++;
        }

        string prefix = isNegative ? "-" : "";
        return $"{prefix}{mantissa:F4}E+{exp:D3}";
    }

    private static unsafe BigInteger AddMagnitudesDirect(
        uint[] hi, int lenHi,
        uint[] lo, int lenLo, uint loInline,
        bool negative)
    {
        bool carryOut = false;
        bool allMax = true;
        for (int k = lenHi - 1; k >= lenLo; k--)
        {
            if (hi[k] != uint.MaxValue)
            {
                allMax = false;
                break;
            }
        }

        if (allMax)
        {
            for (int j = lenLo - 1; j >= 0; j--)
            {
                uint lVal = lo != null ? lo[j] : loInline;
                ulong s = (ulong)hi[j] + lVal;
                if (s > uint.MaxValue)
                {
                    carryOut = true;
                    break;
                }
                if (s < uint.MaxValue)
                {
                    carryOut = false;
                    break;
                }
            }
        }

        int resLen = carryOut ? lenHi + 1 : lenHi;
        uint[] res = new uint[resLen];

        fixed (uint* pHi = hi)
        fixed (uint* pRes = res)
        {
            ulong c = 0;
            if (lo != null)
            {
                fixed (uint* pLo = lo)
                {
                    for (int i = 0; i < lenLo; i++)
                    {
                        ulong s = (ulong)pHi[i] + pLo[i] + c;
                        pRes[i] = (uint)s;
                        c = s >> 32;
                    }
                }
            }
            else
            {
                ulong s0 = (ulong)pHi[0] + loInline;
                pRes[0] = (uint)s0;
                c = s0 >> 32;
            }

            for (int i = lenLo; i < lenHi; i++)
            {
                if (c == 0)
                {
                    long bytes = (long)(lenHi - i) * 4;
                    Buffer.MemoryCopy(pHi + i, pRes + i, bytes, bytes);
                    break;
                }
                ulong s = (ulong)pHi[i] + c;
                pRes[i] = (uint)s;
                c = s >> 32;
            }

            if (carryOut)
            {
                pRes[lenHi] = (uint)c;
            }
        }

        return MakeCanonicalDirect(negative, res);
    }

    private static unsafe BigInteger SubMagnitudesDirect(
        uint[] hi, int lenHi,
        uint[] lo, int lenLo, uint loInline,
        bool negative)
    {
        int topDiff;
        if (lenHi > lenLo)
        {
            topDiff = lenHi - 1;
        }
        else
        {
            topDiff = lenHi - 1;
            while (topDiff >= 0 && hi[topDiff] == lo[topDiff])
            {
                topDiff--;
            }
            if (topDiff < 0)
            {
                return BigInteger.Zero;
            }
        }

        int allocLen = topDiff + 1;
        uint[] res = new uint[allocLen];
        int actualLoLen = Math.Min(lenLo, allocLen);

        fixed (uint* pHi = hi)
        fixed (uint* pRes = res)
        {
            long borrow = 0;
            if (lo != null)
            {
                fixed (uint* pLo = lo)
                {
                    for (int i = 0; i < actualLoLen; i++)
                    {
                        long d = (long)pHi[i] - (long)pLo[i] - borrow;
                        pRes[i] = unchecked((uint)d);
                        borrow = d < 0 ? 1L : 0L;
                    }
                }
            }
            else if (actualLoLen > 0)
            {
                long d0 = (long)pHi[0] - (long)loInline;
                pRes[0] = unchecked((uint)d0);
                borrow = d0 < 0 ? 1L : 0L;
            }

            for (int i = actualLoLen; i < allocLen; i++)
            {
                if (borrow == 0)
                {
                    long bytes = (long)(allocLen - i) * 4;
                    Buffer.MemoryCopy(pHi + i, pRes + i, bytes, bytes);
                    break;
                }
                long d = (long)pHi[i] - borrow;
                pRes[i] = unchecked((uint)d);
                borrow = d < 0 ? 1L : 0L;
            }
        }

        int actual = allocLen;
        while (actual > 0 && res[actual - 1] == 0u)
        {
            actual--;
        }

        if (actual == 0)
        {
            return BigInteger.Zero;
        }
        if (actual == 1)
        {
            ulong val = res[0];
            return negative ? -(BigInteger)val : (BigInteger)val;
        }
        if (actual != allocLen)
        {
            Array.Resize(ref res, actual);
        }

        return MakeCanonicalDirect(negative, res);
    }

    private static bool HasBorrowBelow(
        uint[] hiBits, int hiLen, uint hiInl,
        uint[] loBits, int loLen, uint loInl,
        int index)
    {
        for (int j = index - 1; j >= 0; j--)
        {
            uint hv = j < hiLen ? (hiBits != null ? hiBits[j] : hiInl) : 0u;
            uint lv = j < loLen ? (loBits != null ? loBits[j] : loInl) : 0u;
            if (hv != lv)
            {
                return hv < lv;
            }
        }
        return false;
    }

    private static BigInteger MakeCanonicalSlice(uint[] bits, int len)
    {
        if (len == 0) return BigInteger.Zero;
        if (len == 1) return (BigInteger)(ulong)bits[0];
        if (bits.Length == len) return MakeCanonicalDirect(false, bits);
        uint[] copy = new uint[len];
        Array.Copy(bits, 0, copy, 0, len);
        return MakeCanonicalDirect(false, copy);
    }

    private static unsafe int FastCompareCore(int sA, uint[] bA, int sB, uint[] bB)
    {
        int lenA = GetEffectiveLength(sA, bA);
        int lenB = GetEffectiveLength(sB, bB);

        int effSignA = lenA == 0 ? 0 : (sA < 0 ? -1 : 1);
        int effSignB = lenB == 0 ? 0 : (sB < 0 ? -1 : 1);

        if (effSignA != effSignB)
        {
            return effSignA < effSignB ? -1 : 1;
        }
        if (effSignA == 0)
        {
            return 0;
        }

        int cmpMag = CompareMagnitudes(sA, bA, lenA, sB, bB, lenB);
        return effSignA > 0 ? cmpMag : -cmpMag;
    }

    private static unsafe int CompareMagnitudes(int sA, uint[] bA, int lenA, int sB, uint[] bB, int lenB)
    {
        if (lenA != lenB)
        {
            return lenA < lenB ? -1 : 1;
        }
        if (lenA == 0)
        {
            return 0;
        }
        if (lenA == 1)
        {
            uint mA = bA != null ? bA[0] : AbsInline(sA);
            uint mB = bB != null ? bB[0] : AbsInline(sB);
            return mA == mB ? 0 : (mA < mB ? -1 : 1);
        }

        int top = lenA - 1;
        if (bA[top] != bB[top])
        {
            return bA[top] < bB[top] ? -1 : 1;
        }

        fixed (uint* pA = bA)
        fixed (uint* pB = bB)
        {
            int i = top - 1;
            while (i >= 1)
            {
                ulong qA = *(ulong*)(pA + i - 1);
                ulong qB = *(ulong*)(pB + i - 1);
                if (qA != qB)
                {
                    if (pA[i] != pB[i])
                    {
                        return pA[i] < pB[i] ? -1 : 1;
                    }
                    return pA[i - 1] < pB[i - 1] ? -1 : 1;
                }
                i -= 2;
            }

            if (i == 0 && pA[0] != pB[0])
            {
                return pA[0] < pB[0] ? -1 : 1;
            }
        }

        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint AbsInline(int sign)
    {
        return sign < 0 ? unchecked((uint)(-(long)sign)) : (uint)sign;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetEffectiveLength(int sign, uint[] bits)
    {
        if (bits == null)
        {
            return sign == 0 ? 0 : 1;
        }

        int i = bits.Length - 1;
        while (i >= 0 && bits[i] == 0u)
        {
            i--;
        }
        return i + 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int BitLen32(uint v)
    {
        int bits = 0;
        while (v != 0u)
        {
            v >>= 1;
            bits++;
        }
        return bits;
    }
}
