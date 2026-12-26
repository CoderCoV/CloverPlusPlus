# CloverPlusPlus (Clover++)

> **Disclaimer:**  
> This mod was developed with the assistance of artificial intelligence (**Google Antigravity**) through pair programming with the player. The codebase was built by decompiling the game, profiling critical performance bottlenecks, and creating targeted Harmony patches.

---

## 🍀 Overview

**CloverPlusPlus** is an essential performance, stability, and bugfix mod for **CloverPit**.

When surviving deep into **high deadlines**, setting up powerful charm synergies, or accumulating massive fortunes of coins and tickets, the vanilla game begins to suffer from severe performance degradation, engine freezes, and game-breaking softlocks. 

CloverPlusPlus resolves these issues completely under the hood while keeping game balance, mechanics, and rules **100% vanilla**:

* **No freezes on colossal payouts & high deadlines:** Eliminates multi-second freezes when computing huge deadline debts, pattern values, and astronomical coin/ticket numbers.
* **Clover tickets never reset to zero:** Fixes 64-bit integer overflow bugs across ticket balances, lifetime ticket stats, and deadline rewards, and brings ticket HUD animations in line with coins.
* **Camera never diverges into the void:** Ending a round at high transition speeds reliably transitions to the ATM instead of flinging the camera outside the room and softlocking the game.
* **Fast, compact & throttled autosaves:** Removes save-time GC stalls via in-place XOR encryption, compact JSON serialization, and cooldown throttling on repetitive deep-run autosaves.
* **No shop softlocks or wasted CPU cycles:** Prevents infinite restock loops, eliminates millions of per-frame enum/dictionary/Steam API calls, skips redundant per-frame UI and `Strings.Sanitize` work, and removes multi-limb `BigInteger` divisions across UI and slot calculations.
* **No background network spam:** Silenced an aggressive background Twitch polling loop that was spamming hundreds of network requests per minute during singleplayer runs.
* **100% save file compatibility:** Existing and modded saves remain fully compatible with vanilla CloverPit, and Steam achievements continue to unlock normally.

---

## 📦 Installation

### Automatic (Recommended)
1. Install via **Thunderstore Mod Manager** or **r2modman** by clicking **"Install with Mod Manager"**.
2. The mod manager will automatically handle all dependencies (including **BepInExPack**).
3. Launch the game through the mod manager.

### Manual Installation
1. Install **BepInExPack** (v5.4.2305 or newer) for Unity games.
2. Download this mod and extract `CloverPlusPlus.dll` into:
   ```text
   <CloverPit Directory>/BepInEx/plugins/
   ```
3. Launch the game normally via Steam.

---

## 🛠️ Detailed Breakdown of Fixes

### 1. Instant Scientific Notation, O(1) Comparisons & Single-Allocation `BigInteger` Math
* **The Problem:** Vanilla uses .NET's `BigInteger.ToString("E4")`, which takes billions of CPU cycles on multi-thousand-digit numbers in deep deadlines. Additionally, per-frame equality/difference checks and Mono's `BigInteger` operators allocate duplicate multi-kilobyte arrays on the Large Object Heap on every coin deposit, UI animation step, and ATM update. Extreme pattern multipliers can also push `Pattern_ValueOverall_Get` into `double.PositiveInfinity` before `new BigInteger(...)`, crashing pattern payout calculations.
* **The Fix:**
  * Extracts the top limbs to compute `ToStringSmart` via logarithms in `O(1)` time for numbers of arbitrary scale, backed by a 512-slot identity cache.
  * Implements fast `O(1)` `BigInteger` comparisons (`FastCompare`, `FastEquals`, `CompareSum`, difference helpers) and exact single-allocation `FastAdd` / `FastSubtract` / `FastMulDiv100` (`BigIntHelper`) across coin deposits, debt checks, and ATM interest math.
  * Transpiles `GeneralUiScript.Update` and `ATMScript.UpdateStrings` to format large coin deltas and projected ATM interest directly from top integer limbs with zero intermediate `BigInteger` LOH allocations.
  * Guards `_ComputePatternValue` against `double.PositiveInfinity` / `NaN` / overflow when converting pattern multipliers to `BigInteger`.

### 2. High-Deadline Debt Progression & UI Math Optimization
* **The Problem:** Vanilla `FCall_DebtNext` recomputes out-of-range deadline multipliers via long `BigInteger` loops, and `DebtGetExt`, `RestockCost_Get`, `NextDepositAmmountGet`, `BurningLevelSet`, and `PosterScript` repeatedly execute heavy multi-limb `BigInteger` divisions every frame.
* **The Fix:**
  * Targets only the out-of-range multiplier loop inside `FCall_DebtNext` via an IL transpiler (`ComputeAndSetOutOfRangeMult`), preserving 100% exact vanilla debt math and remaining resilient across game updates.
  * Adds a multi-key `DebtGetExt` cache with epoch invalidation and cached `/ 20` fast paths for store restock costs and ATM deposit amounts, plus a negative-index guard.
  * Eliminates `BigInteger` divisions in `BurningLevelSet` and `PosterScript` (`FontSizePercGet_SymbolsValue` / `GetColorString_SymbolValue`).

### 3. 64-Bit Ticket Overflow Protection & HUD Fixes
* **The Problem:** Ticket balances, `stats_TicketsEarned`, and deadline ticket rewards (`DeadlineReward_CloverTickets` / `_Extras`) are stored as signed 64-bit integers (`long`) and wrap to negative (resetting to 0) past `9.22 × 10^18`. The deadline bonus screen also lacked scientific formatting for huge ticket rewards, and the HUD ticker took minutes to animate large gains while the ticket machine played a phantom dispense animation on load.
* **The Fix:**
  * Applies saturation clamping (`long.MaxValue`) across ticket additions, `stats_TicketsEarned`, and deadline rewards (including combined reward sums), plus recovery from negative overflowed saves.
  * Formats deadline bonus ticket rewards with `ToStringSmart`.
  * Updates `GeneralUiScript.Update` ticket animations to match coins (instant snap above `int.MaxValue`, 1.05s gain pause, `ToStringSmart` formatting, and instant load sync) and synchronizes `TicketMachineScript` on start.

### 4. Camera Stability & Frame-Time Spike Protection
* **The Problem:** At 2x–4x transition speeds, Euler interpolation (`Mathf.Lerp`) can overshoot and diverge during frame-time spikes, flinging the camera out of the room and softlocking the round.
* **The Fix:** Caps `Time.maximumDeltaTime` at `0.05f` (`CameraGameDeltaTimePatch`), bounds the per-frame interpolation multiplier (`<= 0.95f`), and adds a recovery failsafe that snaps the camera back to target if it ever drifts out of bounds.

### 5. Fast, Compact & Throttled Autosaves
* **The Problem:** Vanilla save encryption built strings character-by-character, pretty-printed huge `BigInteger` byte arrays into multi-megabyte JSON files, and saved repeatedly during store rerolls, phone actions, and spin starts.
* **The Fix:**
  * Performs XOR encryption/decryption in-place in a reusable `char[]` buffer with zero intermediate string allocations.
  * Disables JSON indentation (`prettyPrint = false`) for `Data.GameData`, shrinking save files significantly while staying 100% compatible with vanilla `JsonUtility.FromJson`.
  * Throttles repetitive background autosaves (20s cooldown) at deep deadlines (`debtIndex >= 250` or serialized JSON `>= 250 KB`) while leaving critical saves (new game, deadline completion, death, menu) untouched.

### 6. Safe Capsule Shop Restock Guard
* **The Problem:** `StoreCapsuleScript.Restock` looped indefinitely (`do ... while`) if every remaining unbought charm was forbidden under the current deadline rules.
* **The Fix:** Checks upfront whether at least one valid unbought charm exists; if none remain, cleanly leaves store slots empty and resets temporary store discounts without hanging.

### 7. Slot Machine UI, String Sanitization, Bet Cost & Raycast Optimizations
* **The Problem:**
  * `SlotMachineScript.TopTextUpdate` re-ran `Strings.Sanitize` on every frame even when the short display string had not changed, and `Strings.Sanitize` eagerly evaluated `DebtGet().ToStringSmart()` and scanned 250+ tags even for plain or inline-only strings.
  * Vanilla divided `BigInteger` values per frame in `GetHypotehticalMaxSpinsBuyable`, and every 3D menu button ran an independent `Physics.RaycastNonAlloc` per frame.
* **The Fix:**
  * Skips `TopTextUpdate` work on idle frames when text/color state is unchanged, adds a single-pass fast path in `Strings.Sanitize` for strings without `[...]` tags, and lazily evaluates dynamic bracket tags (`[DEBT_NEXT]`, `[REWARD_DEBT_AMMOUNT]`, `[INTEREST_REV]`, `[2X_INTEREST_REV]`, `[3X_INTEREST_REV]`, `[K_TAROT_REWARD]`) only when present in the input string.
  * Replaces `BigInteger` division in `GetHypotehticalMaxSpinsBuyable` with bounded multiplication, tightens `TopTextSet_BetCost` caching, and caches menu hover raycasts once per frame (`Time.frameCount`).

### 8. Per-Frame Engine Loop, Lookup & Steam API Optimizations
* **The Problem:**
  * Vanilla re-validated `powerupsData`, `patternsData`, and `symbolsData` thousands of times per second (`_Ensure*Array`), generating tens of millions of `EnumEntryToString<T>` string allocations.
  * `PowerupScript.GetPowerup_Quick`, `IsEquipped_Quick`, and `IsInDrawer_Quick` performed double `Dictionary` lookups and native Unity `null` checks millions of times inside `GameplayMaster.Update`, while `SymbolsValueList_Order`, `SymbolsChanceList_Order`, and `PatternsValueList_Order` recomputed symbol/pattern values on every `O(N^2)` comparison.
  * `PlatformAPI_Steam.OwnsDlc1_UnholyFusion` queried native Steamworks dozens of times per frame, and `PowerupScript.MaterialRefresh` / `MaterialColorReset` fetched modifiers twice and reassigned `sharedMaterial.color` every frame.
* **The Fix:**
  * Skips redundant `_EnsurePowerupDataArray`, `_EnsurePatternsArray`, and `_EnsureSymbolsArray` scans once the `GameplayData` instance and backing arrays are verified.
  * Maps `PowerupScript` lookups to a flat `O(1)` array synchronized on spawn/destroy/init (`PowerupLookupPatch`), and precomputes symbol/pattern values once per element before sorting (`GameplayListsOrderPatch`).
  * Caches Steam DLC ownership checks with a 5-second refresh interval (`PlatformDlcCachePatch`), and streamlines `MaterialRefresh` / `MaterialColorReset` (`PowerupVisualPatch`) to read modifiers once and skip redundant color writes while preserving all vanilla blink animations and effects.

### 9. Background Twitch Network Spam Elimination
* **The Problem:** A 0.5s polling loop repeatedly requested device OAuth tokens and logged out while signed out, spamming HTTP 400 errors during singleplayer runs.
* **The Fix:** Keeps Twitch auth polling idle while logged out until the player explicitly initiates login in settings.

---

## ⚙️ Compatibility & Technical Info
* **Target Game:** CloverPit (Steam, Unity 6 Mono)
* **Dependencies:** BepInExPack (v5.4.x)
* **Saves:** 100% backward & forward compatible with vanilla saves.
* **Achievements:** Steam achievements continue to unlock normally.
