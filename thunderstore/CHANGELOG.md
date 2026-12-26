## v1.0.4

### Performance Optimizations
- **Single-Allocation Exact `BigInteger` Arithmetic:** Bypassed Mono's double-array allocation and `Array.Copy` overhead in `FastAdd`, `FastSubtract`, and `FastMulDiv100` (`BigIntHelper`) across coin deposits, debt checks, restock costs, and interest calculations while keeping 100% exact vanilla math.
- **Zero-Allocation Coin & ATM UI Updates:** Transpiled `GeneralUiScript.Update` (`UpdateCoinsUiFast`) and `ATMScript.UpdateStrings` (`UpdateInterestDisplayFast`) to format coin deltas and projected interest directly from top integer limbs without allocating intermediate `BigInteger` objects.
- **O(1) `BigInteger` Comparisons & Difference Checks:** Added fast limb-length/top-limb comparisons (`FastCompare`, `FastEquals`, `CompareSum`, `IsGreaterOrEqualDiff`, `IsDiffLessThan`) with an identity cache and multi-slot `DebtGetExt` cache across `GameplayMaster`, `PromptGuideScript`, `GeneralUiScript`, and UI/store hotspots.
- **Lazy Tag Evaluation in `Strings.Sanitize`:** Transpiled dynamic bracket tag replacements (`[DEBT_NEXT]`, `[REWARD_DEBT_AMMOUNT]`, `[INTEREST_REV]`, `[2X_INTEREST_REV]`, `[3X_INTEREST_REV]`, `[K_TAROT_REWARD]`) so they are only computed when the input string actually contains those tags.

### Stability
- **Frame-Time Spike Clamp:** Capped `Time.maximumDeltaTime` to `0.05f` in `CameraGame.Awake` (`CameraGameDeltaTimePatch`) to keep camera lerps, UI timers, and animations bounded across autosave or GC hitches.

## v1.0.3

### Performance Optimizations
- **Eliminated Repeated Array Validation & Enum Allocation Churn:** Cached verified `powerupsData`, `patternsData`, and `symbolsData` references (`EnsureDataArraysPatch`), eliminating tens of millions of redundant `EnumEntryToString<T>` calls and over a gigabyte of GC allocations during gameplay.
- **O(1) Charm Instance & State Lookups:** Added a flat array index for `PowerupScript.GetPowerup_Quick`, `IsEquipped_Quick`, and `IsInDrawer_Quick` (`PowerupLookupPatch`), replacing repeated `Dictionary` lookups and native Unity `null` checks.
- **Single-Pass Symbol & Pattern List Sorting:** Precomputed symbol/pattern values and chances once per entry before sorting in `SymbolsValueList_Order`, `SymbolsChanceList_Order`, and `PatternsValueList_Order` (`GameplayListsOrderPatch`), cutting per-frame `GameplayMaster.Update` overhead while preserving exact vanilla ordering.
- **Steam DLC Check Caching:** Cached `PlatformAPI_Steam.OwnsDlc1_UnholyFusion` with a 5-second refresh interval (`PlatformDlcCachePatch`) instead of querying Steamworks dozens of times per frame.
- **Charm Visual & Material Refresh Cleanup:** Streamlined `PowerupScript.MaterialRefresh` and `MaterialColorReset` (`PowerupVisualPatch`) to look up modifiers once per frame and skip redundant `sharedMaterial.color` writes while keeping all vanilla blink animations and effects intact.

## v1.0.2

### Bugfixes & Vanilla Parity
- **Exact Vanilla Debt Math:** Reworked `FCall_DebtNext` optimization into a targeted IL transpiler (`ComputeAndSetOutOfRangeMult`), keeping all deadline progression 100% identical to vanilla and safe across game updates.
- **Clover Ticket Overflow & HUD Fixes:**
  - Added saturation clamping to `stats_TicketsEarned`, deadline ticket rewards, and combined reward sums to prevent 64-bit overflows.
  - Formatted deadline bonus ticket text with `ToStringSmart` for large rewards.
  - Fixed ticket HUD counter animations (`GeneralUiScript.Update`) to match coin behavior (instant snap above `int.MaxValue`, 1.05s gain pause, `ToStringSmart` formatting, and clean sync on save load).
- **Safe Store Restock Safeguard:** Replaced the forced restock fallback with an upfront availability check and clean discount reset when no valid unbought charms remain.

### Performance Optimizations
- **High-Deadline Debt & Restock Caching:** Added multi-key `DebtGetExt` caching with epoch invalidation and fast `/ 20` paths for store restock cost and ATM deposit amounts.
- **Unlimited-Scale Scientific Formatting:** Improved `ToStringSmart` with a 512-slot cache and `O(1)` bit-scan logarithm formatting for arbitrary `BigInteger` sizes without `double` overflow.
- **Compact & Throttled Saves:** Saved `Data.GameData` without JSON indentation (`prettyPrint = false`) to reduce multi-limb save size, and throttled repetitive background autosaves (20s cooldown) at deep deadlines (`debtIndex >= 250` or `>= 250 KB`).
- **String Sanitization & UI:** Eliminated per-frame `Strings.Sanitize` calls on static slot machine top text (`TopTextUpdate`), added a single-pass fast path for non-bracketed strings with safe flag tracking, removed `BigInteger` divisions in `BurningLevelSet` and `PosterScript`, and tightened bet cost caching.
- **Clean Logging:** Updated plugin version to `1.0.2` and removed duplicate `[CloverPlusPlus]` prefixes from BepInEx log messages.
