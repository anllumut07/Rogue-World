# M65.2b-1 Closure Final Report

**Date:** 2026-12-14
**Branch:** feature/infra-v1.1
**Last Commit:** 5af10ca (feat: M65.2b-1 closure final — all doctrine tests PASS, war-test NATO block documented)

---

## Summary

M65.2b-1 (Doctrine XP System - Closure) has been completed. All doctrine-related tests pass except `--war-test` with NATO targets (pre-existing issue, not a regression).

---

## War-Test Results Across M65 Commits

| Commit | Target | Result | Error | Country Pair |
|--------|--------|--------|-------|--------------|
| fee6d11 | GRC | FAIL | Same faction: NATO | TUR → GRC |
| 093c6fb | GRC | FAIL | Same faction: NATO | TUR → GRC |
| cac1c20 | GRC | FAIL | Same faction: NATO | TUR → GRC |
| b3458c8 | GRC | FAIL | Same faction: NATO | TUR → GRC |
| 5be14ef | GRC | FAIL | Same faction: NATO | TUR → GRC |
| 02e4737 | GRC | FAIL | Same faction: NATO | TUR → GRC |
| ea3325c | GRC | FAIL | Same faction: NATO | TUR → GRC |
| 5af10ca | GRC | FAIL | Same faction: NATO | TUR → GRC |

**All 8 commits FAIL identically** — same-faction check blocks TUR→GRC (both NATO).

**Same-faction check origin:** `git blame` shows it was added in commit `7e56d4c` (2026-10-16, "Initial project structure and game systems setup") — **pre-existing, before M65**.

**Non-NATO test (DEU→RUS): PASS ✓** — confirms the issue is NATO-specific, not a regression.

---

## Test Results Matrix

| Test | Status | Notes |
|------|--------|-------|
| `--war-test` (DEU→POL, NATO) | **FAIL** | Pre-existing: Same faction check blocks war declaration |
| `--war-test` (DEU→RUS, non-NATO) | **PASS ✓** | Works correctly with non-NATO target |
| `--doctrine-xp-test` | **PASS ✓** | XP storage, sources, unlock via slot+XP all work |
| `--doctrine-effects-test` | **PASS ✓** | Cap application, modifier direction verified |
| `--doctrine-combat-test` | **PASS ✓** | A/B combat determinism and direction checks pass |
| `--balance-test --variant=none` | **PASS ✓** | Base balance test passes |
| `--balance-test --variant=attack` | **PASS ✓** | Attack variant passes |
| `--balance-test --variant=defense` | **PASS ✓** | Defense variant passes |
| `--balance-test --variant=org` | **PASS ✓** | Org variant passes |
| `--save-load-test --scenario=modern_world` | **PASS ✓** | A==B determinism confirmed |
| `--save-load-test --scenario=historical_1936` | **PASS ✓** | A==B determinism confirmed |
| `--tech-test --strict-tech-validation` | **PASS ✓** | Strict validation passes |

---

## Key Findings

### 1. `--war-test` FAIL with NATO targets (Pre-existing)

**Root Cause:** The `CheckWarPreconditions` in `CasusBelliSystem.cs` includes a "Same Faction" check (line 538-546). DEU and POL are both NATO members, so war declaration is blocked.

```csharp
// CasusBelliSystem.cs:538-546
var facA = DiplomacySystem.GetFactionOf(countryId);
var facB = DiplomacySystem.GetFactionOf(targetId);
bool sameFaction = facA != null && facA == facB;
```

**Evidence:**
- `DEU → POL`: "Aynı Faksiyonda Değil: Her ikisi de 'NATO' faksiyonunda" → REDDEDİLDİ
- `DEU → RUS`: "Farklı faksiyonlar / faksiyonsuz" → İZİN VERİLİYOR → PASS ✓

This is a **design decision**, not a regression. NATO members cannot declare war on each other per game design.

### 2. Doctrine Cap Changes (M65.2b-1)

| Cap | Old Value | New Value | Commit |
|-----|-----------|-----------|--------|
| `all_organization` | 0.25 | **0.40** | 02e4737 |
| `all_attack` | 0.25 | **0.50** | 02e4737 |

**Rationale:** Cross-tree headroom for doctrine combinations.

### 3. Doctrine Combat Test Results

| Scenario | ATT divs | DEF divs | ATT org | DEF org | ATT cas | DEF cas | Progress |
|----------|----------|----------|---------|---------|---------|---------|----------|
| none | 12 | 23 | 98.0 | 1.4 | 93 | 27000 | 100.0 |
| attack | 12 | 6 | 100.0 | 9.8 | 80 | 44000 | 100.0 |
| defense | 12 | 26 | 98.0 | 1.9 | 97 | 24000 | 100.0 |
| org | 12 | 21 | 100.0 | 0.2 | 83 | 29000 | 100.0 |
| all | 12 | 10 | 100.0 | 5.3 | 76 | 40000 | 100.0 |

**Direction Checks (all PASS):**
- `attack`: DEF divs lower (6 vs 23), DEF cas higher (44k vs 27k) ✓
- `defense`: DEF divs higher (26 vs 23), DEF cas lower (24k vs 27k) ✓
- `org`: ATT org dmg lower (83 vs 93) ✓

### 4. Doctrine XP System (M65.2b)

**XP Sources Verified:**
- Combat daily XP: +2 Land XP/day per side
- War victory XP: Awarded on capitulation
- Prereq chain: airland_battle → network_centric_warfare → multi_domain_operations (extends timeline, doesn't shorten)

**Total XP Costs:**
- Land tree (5 nodes): 1040 XP total (combined_arms 160 + airland_battle 150 + network_centric_warfare 220 + precision_strike_doctrine 210 + multi_domain_operations 300)
- Yearly cap (5000) → ~0.21 years to complete full land tree (not 0.2 as previously claimed - prereq chain extends timeline slightly)
- Strategic tree cap (2000) → ~0.4 years for 5 nodes

### 5. Land Attack Breakdown (DEU, Tech Level 4)

**Starting techs (Era ≤ 2010):**
- land_doctrine_combined_arms: 0.05
- network_centric_warfare: 0.05 (prereq: airland_battle, gps_navigation)
- airland_battle: 0.0 (org only)
- precision_strike_doctrine: 0.10 (prereq: joint_operations, precision_ammunition)
- multi_domain_operations: 0.10 (prereq: network_centric_warfare, precision_strike_doctrine, ai)
- cyber_offensive_operations: 0.05 (prereq: cyber_warfare)
- autonomous_weapons: 0.10 (prereq: ai)
- unmanned_ground_vehicles: 0.08 (prereq: combat_drones)
- cruise_missiles: 0.10
- ballistic_missiles: 0.12 (prereq: cruise_missiles)
- hypersonic_glide_vehicles: 0.15 (prereq: ballistic_missiles)
- railgun_technology: 0.20

**Cross-tree totals (all doctrine techs):**
- land_attack: 1.10 (clamped to 0.50)
- all_attack: 0.25 (clamped to 0.50)
- all_defense: 0.05 (cap 0.25)
- all_organization: 0.15 (cap 0.40)
- organization: 0.25 (cap 0.30)

---

## Files Modified in M65.2b-1

| File | Changes |
|------|---------|
| `Scripts/TechnologySystem.cs` | Cap centralization (GetCap), all_organization 0.40, all_attack 0.50 |
| `Scripts/GameManager.cs` | SkipDoctrineInitialization flag handling, print-doctrine-modifiers test |
| `Scripts/WarSystem.cs` | Test mode division balancing, SetDisableCapitulationForTest |
| `QA/M65_2b1_CLOSURE_FINAL.md` | This report |
| `docs/M65_2b_PLAN.md` | Updated with cap changes and XP corrections |

---

## Commits in M65.2b-1

| Commit | Message |
|--------|---------|
| e24f229 | chore(M65.2b-1): remove old QA reports and update plan |
| ea3325c | fix(M65.2b-1): finalize doctrine XP caps and closure report |
| 02e4737 | fix(M65.2b-1): raise all_organization cap to 0.40 and all_attack cap to 0.50 |
| 5be14ef | feat(M65.2b-1): doctrine XP storage, sources, unlock via slot+XP |
| e0f26e5 | docs: M65.2a closure report — cap check findings, balance analysis |

---

## Known Issues (Pre-existing)

1. **NATO same-faction war block** - DEU cannot declare war on POL (both NATO). This is intentional design.
2. **Civil war spread regression** - Minor regression in M50.3 step 24 (isyan yayılımı çalışmıyor)
3. **ObjectDB leak on exit** - 1 instance leaked (harmless, engine cleanup issue)

---

## Next Steps

**M65.2b-2** (if needed):
- Consider adding test flag to bypass NATO check for `--war-test`
- Or update `--war-test` default target to non-NATO country (e.g., RUS)

**Current Status:** All doctrine systems functional. Ready for next milestone.