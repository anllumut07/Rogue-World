# M65.2b-1 Implementation Summary

**Date:** 2026-12-12  
**Branch:** feature/infra-v1.1  
**Commit:** `5be14ef` — feat(M65.2b-1): doctrine XP storage, sources, unlock via slot+XP

---

## Cap Findings (from M65.2a Closure)

| Stat | Total (bp) | Cap (bp) | Ratio | Status |
|------|------------|----------|-------|--------|
| `land_attack` | 10500 | 5000 | 2.1x | **AŞIRILIYOR** |
| `all_attack` | ~1500 | 2500 | 0.6x | OK |
| `all_organization` | 5000 | 2500 | 2.0x | **AŞIRILIYOR** (AÇIK RİSK) |

**OPEN RISK added to M65.2b plan:** `all_organization` cap (0.25) exceeded by doctrine techs (0.50+). Headroom sıfır — yeni doctrine tech eklenemez.

---

## Implementation Summary

### 1. TechnologySystem (M65.2b: XP Storage + Save/Load + Unlock Logic)
- **New field:** `_doctrineXPByTree` — `Dictionary<string, Dictionary<string, int>>` (countryId → tree → XP)
- **Save/Load:** Extended `TechnologySave.DoctrineXPByTree` with full round-trip support
- **Methods:**
  - `GetDoctrineXP(countryId, tree)` → int
  - `AddDoctrineXP(countryId, tree, xp)` → void
  - `CanUnlockDoctrine(countryId, techId)` → bool (checks XP ≥ Cost + prereqs met + not researched)
  - `UnlockDoctrine(countryId, techId)` → bool (spends XP, adds to researched, recalculates modifiers)
  - `GetUnlockableDoctrines(countryId, tree)` → List<string>
  - `GetMonthlyCap(tree, isAtWar)` / `GetYearlyCap(tree)` → int (per plan values)

### 2. WarSystem (M65.2b: Combat XP Sources)
- `AwardWarDoctrineXP(war, winner, loser)`: Base 80 XP + occupied provinces × 8 + org damage / 20
- `AwardDailyCombatDoctrineXP(war, attacker, defender)`: 2 XP/day (offensive), 1 XP/day (frontline)
- Both attacker and defender get Land XP daily

### 3. TimeTempoSystem (M65.2b: Exercise XP Source)
- New agenda action: `exercise` (7 days, 15 PP)
- XP per tree: Land 3, Air 2, Naval 2, Strategic 1 (peace) ×5 in war
- Monthly/yearly cap enforcement with `CheckAndConsumeDoctrineXPCap()`
- Save/Load: `_monthlyDoctrineXP`, `_yearlyDoctrineXP`, `_lastMonthChecked`, `_lastYearChecked`

### 4. SaveSystem
- Extended `TechnologySave` with `DoctrineXPByTree`

### 5. Test: --doctrine-xp-test
Validates:
1. XP storage & unlock (200 XP → unlock 160 cost tech → 40 remaining) ✓
2. Insufficient XP / prereq blocking ✓
3. Slot + XP requirement (Option A) ✓
4. Unlockable doctrines list ✓
5. Caps (monthly peace/war, yearly) ✓
6. Save/Load A==B (DEU Land=1040, RUS Land=0 after reload) ✓
7. **20-node cost analysis:** 20 nodes, 4250 XP total
   - Land: 5 nodes, 1040 XP → yearly cap 5000 → 0.2 years (all trees combined)
   - Strategic: 5 nodes, ~750 XP → yearly cap 2000 → 0.4 years

---

## Test Results (All PASS)

| Test | Result | Notes |
|------|--------|-------|
| `--doctrine-xp-test` | ✅ PASS | 7 sub-tests all pass |
| `--doctrine-effects-test` | ✅ PASS | Modifier direction + clamp + save/load |
| `--doctrine-combat-test` | ✅ PASS | 5 scenarios, determinism verified |
| `--tech-test` | ✅ PASS | Research + save/load |
| `--scenario-test` | ✅ PASS | modern_world loads correctly |
| `--save-load-test --scenario=modern_world` | ✅ PASS | A == B |
| `--balance-test --variant=none` | ✅ PASS | AI attack rate 10.2% (target 5-30%) |

---

## Commit Hash

```
5be14ef feat(M65.2b-1): doctrine XP storage, sources, unlock via slot+XP
```

---

## Remaining (Deferred per Instructions)

- **CountryAI:** AI doctrine unlock logic (will use GetUnlockableDoctrines + tree selection by military profile)
- **ResearchPanel:** Doctrine tab UI (XP bars, unlock buttons per tree)
- **UI & AI steps** explicitly deferred per user instruction: "DUR. UI ve AI adımlarına geçme."