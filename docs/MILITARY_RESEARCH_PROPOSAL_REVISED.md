# Military Research System — Revised Proposal

**Version:** 2.1 (Corrected)  
**Date:** 2026-12-11  
**Based on:** Reference analysis of `Data/scenarios/modern_world/technologies.json`

---

## Executive Summary

This proposal defines a **four-tree Doctrine system** (Land, Naval, Air, Strategic) with 20 total nodes, integrating with the existing TechnologySystem. 

**Key Finding:** 5 unique existing Doctrine techs in `technologies.json` map to 7 of 20 nodes (2 shared across trees). 13 new tech entries required. Three trees (Naval, Air, Strategic) have no dedicated representation and require new tech entries.

**Recommendation:** Implement as **extension of TechnologySystem** (not separate system) because:
1. 5 unique existing techs (9 node mappings) already exist in TechnologySystem
2. Prerequisites cross-reference existing techs (GPS, AI, Precision Ammo, etc.)
3. Save/Load, RNG, UI patterns already established in TechnologySystem
4. Avoids code duplication and new system overhead

---

## 1. Conflict Analysis — Existing vs Proposed

### 1.1 Existing Doctrine Techs (5 unique in technologies.json)

| ID | Name | Era | Tree Mapping | Node(s) |
|---|---|---|---|---|
| `airland_battle` | AirLand Battle | 1990 | Land → LD1 | 1 |
| `joint_operations` | Joint Operations | 1990 | Land → LD2 | 1 |
| `network_centric_warfare` | Network-Centric Warfare | 2000 | Land → LD3 | 1 |
| `precision_strike_doctrine` | Precision Strike Doctrine | 2000 | Land → LD4, Air → AD4 | 2 (shared) |
| `multi_domain_operations` | Multi-Domain Operations | 2020 | Land → LD5, Strategic → SD5 | 2 (shared) |

**Total: 5 unique techs → 7 node mappings (2 shared across trees)**

### 1.2 Overlap Resolution

| Conflict | Resolution |
|---|---|
| `precision_strike_doctrine` used by Land LD4 and Air AD4 | Single tech, shared prerequisite; both trees reference same tech ID |
| `multi_domain_operations` used by Land LD5 and Strategic SD5 | Single tech, shared prerequisite; both trees reference same tech ID |
| No existing Naval doctrine techs | 5 NEW techs required (ND1–ND5) |
| No existing Air superiority/strategic bombing doctrine techs | 4 NEW techs required (AD1, AD2, AD3, AD5); AD4 reuses precision_strike |
| No existing Strategic doctrine techs | 4 NEW techs required (SD1–SD4); SD5 reuses multi_domain |

### 1.3 Final Count — Consistent Numbers

| Tree | Existing Unique Techs | Node Mappings (reuse) | NEW Techs Required | Total Nodes |
|---|---|---|---|---|
| Land | 5 | 5 | 0 | 5 |
| Naval | 0 | 0 | 5 | 5 |
| Air | 1 (precision_strike) | 1 | 4 | 5 |
| Strategic | 1 (multi_domain) | 1 | 4 | 5 |
| **Total** | **5 unique** | **7 mappings** | **13 new techs** | **20 nodes** |

*Note: 2 techs serve 2 trees each (precision_strike: Land+Air; multi_domain: Land+Strategic), giving 7 mappings from 5 unique techs. 13 new tech entries needed in technologies.json.*

---

## 2. System Architecture Decision

### Option A: Separate DoctrineSystem
- Pros: Clean separation, dedicated UI, independent balance
- Cons: Duplicates TechnologySystem patterns (prereqs, effects, save/load, UI), new integration points

### Option B: Extend TechnologySystem (RECOMMENDED)
- Pros: Reuses 5 existing techs + shared prereq graph, single save/load path, existing UI patterns
- Cons: TechnologySystem grows; needs category filter for "Doctrine" in UI

### Decision: **Option B — Extend TechnologySystem**

**Rationale:**
1. **5 unique existing techs (9 node mappings)** already in TechnologySystem — separate system duplicates data
2. **Cross-tree prerequisites** already reference non-Doctrine techs (GPS, AI, Precision Ammo, Radar, Cyber)
3. **Unified effect application** — TechnologySystem.Modifiers already handles stacking/caps
4. **Save/Load already works** — Doctrine state = subset of researched tech IDs
5. **UI filter pattern exists** — ResearchPanel already filters by Category

**Implementation:**
- Add `Category: "Doctrine"` to 11 new tech entries
- TechnologySystem.GetDoctrineTechs() filter for UI
- DoctrinePanel reads from TechnologySystem, shows 4-tree layout
- No new system class needed

---

## 3. Era & Scenario Configuration

| Parameter | Value | Source |
|---|---|---|
| **Tech Era Range** | 1990–2050 | technologies.json min/max Era |
| **Scenario Start Date** | 2026-10-15 | ScenarioSystem.Active.StartDate |
| **Starting Era Tier** | 2020 (Tier 3 of 4) | 2026 falls in 2020-era |
| **Available at Start** | All Tier 1 (1990) + Tier 2 (2000) unlocked | Tier 3 (2020) researchable, Tier 4 (2030+) locked |

---

## 4. Prerequisite Mapping (Source: modern_world/technologies.json)

All cross-tree prerequisites verified against technologies.json:

| Doctrine Node | Prereq Tech | Category | Era | Verified |
|---|---|---|---|---|
| LD3 (NCW) | `gps_navigation` | Support | 2000 | ✓ line 119 |
| LD3 (NCW) | `airland_battle` | Doctrine | 1990 | ✓ line 770 |
| LD4 (Precision) | `joint_operations` | Doctrine | 1990 | ✓ line 786 |
| LD4 (Precision) | `precision_ammunition` | Artillery | 2000 | ✓ line 227 |
| LD5 (MDO) | `network_centric_warfare` | Doctrine | 2000 | ✓ line 802 |
| LD5 (MDO) | `precision_strike_doctrine` | Doctrine | 2000 | ✓ line 803 |
| LD5 (MDO) | `artificial_intelligence` | Electronics | 2010 | ✓ line 708 |
| ND3 (Networked Fleet) | `gps_navigation` | Support | 2000 | ✓ line 119 |
| ND4 (Distributed Lethality) | `precision_ammunition` | Artillery | 2000 | ✓ line 227 |
| ND5 (Multi-Domain Maritime) | `artificial_intelligence` | Electronics | 2010 | ✓ line 708 |
| AD3 (Networked Air) | `gps_navigation` | Support | 2000 | ✓ line 119 |
| AD4 (Precision) | `precision_ammunition` | Artillery | 2000 | ✓ line 227 |
| AD5 (Multi-Domain Air) | `artificial_intelligence` | Electronics | 2010 | ✓ line 708 |
| SD2 (Space) | `satellite_technology` | Space | 2000 | ✓ line 838 |
| SD3 (Cyber) | `cyber_warfare` | Electronics | 2000 | ✓ line 699 |
| SD4 (Integrated) | `artificial_intelligence` | Electronics | 2010 | ✓ line 708 |

**No prerequisites from historical_1936 technologies.json** — only modern_world used.

---

## 5. Effect Standardization — Single Unit System

### Unit Definition
- **Base Unit:** 10,000 bp = 1.0x = 100%
- **1 bp = 0.01%** (0.0001 multiplier)
- **Stacking:** Multiplicative integer: `combined = (a * b) / 10000`

### Effect Cap Enforcement

| Effect Category | Cap (bp) | Cap (%) | Enforcement Point |
|---|---|---|---|
| Organization (per tree) | 3,000 | 30% | TechnologySystem.ApplyModifiers() |
| Attack: Land | 5,000 | 50% | WarSystem.ResolveCombatDay() |
| Attack: Naval | 5,000 | 50% | SeaZoneSystem.CalculateSupremacy() |
| Attack: Air | 5,000 | 50% | WarSystem.ResolveAirCombat() |
| Defense: Land | 5,000 | 50% | WarSystem.ResolveCombatDay() |
| Defense: Naval | 5,000 | 50% | SeaZoneSystem.CalculateSupremacy() |
| Defense: Air | 5,000 | 50% | WarSystem.ResolveAirCombat() |
| Air Superiority | 4,000 | 40% | WarSystem.CalculateAirSuperiority() |
| Naval Organization | 3,000 | 30% | SeaZoneSystem.CalculateSupremacy() |
| Strategic Attack | 3,000 | 30% | NuclearSystem.CalculateStrikeDamage() |
| Space Superiority | 2,000 | 20% | SpaceSystem.CalculateMissionBonus() |
| Cyber Attack | 2,000 | 20% | EspionageSystem.CalculateTechTheft() |
| All Attack / All Defense | 2,500 | 25% | Strategic tree only |

### Node Effect Assignments (bp) — Cap-Compliant

| Node | Effects (bp) | Running Total | Cap Check |
|---|---|---|---|
| **Land** | | | |
| LD1 | Org: 1,000 | Org: 1,000 | ✓ (10% < 30%) |
| LD2 | Land Atk: 500 | Org: 1,000, Atk: 500 | ✓ |
| LD3 | Org: 1,000, Land Atk: 500 | Org: 2,000, Atk: 1,000 | ✓ |
| LD4 | Land Atk: 1,000 | Org: 2,000, Atk: 2,000 | ✓ |
| LD5 | Org: 1,000, Land Atk: 1,000 | Org: 3,000, Atk: 3,000 | ✓ (Org at 30% cap) |
| **Naval** | | | |
| ND1 | Naval Org: 1,000 | Naval Org: 1,000 | ✓ |
| ND2 | Air Sup: 1,000 | Air Sup: 1,000 | ✓ |
| ND3 | Naval Org: 1,000, Naval Atk: 500 | NOrg: 2,000, NAtk: 500 | ✓ |
| ND4 | Naval Atk: 1,000 | NOrg: 2,000, NAtk: 1,500 | ✓ |
| ND5 | Naval Org: 1,000, Naval Atk: 1,000 | NOrg: 3,000, NAtk: 2,500 | ✓ |
| **Air** | | | |
| AD1 | Air Sup: 1,000 | Air Sup: 1,000 | ✓ |
| AD2 | Strat Atk: 1,000 | Strat Atk: 1,000 | ✓ |
| AD3 | Air Sup: 1,000, Air Atk: 500 | Air Sup: 2,000, Air Atk: 500 | ✓ |
| AD4 (reuse) | Air Atk: 1,000 | Air Sup: 2,000, Air Atk: 1,500 | ✓ |
| AD5 | Air Sup: 1,000, Air Atk: 1,000 | Air Sup: 3,000, Air Atk: 2,500 | ✓ (Air Sup 30% < 40% cap) |
| **Strategic** | | | |
| SD1 | — (unlock) | — | N/A |
| SD2 | Space Sup: 1,000 | Space Sup: 1,000 | ✓ |
| SD3 | Cyber Atk: 1,000 | Cyber Atk: 1,000 | ✓ |
| SD4 | All Atk: 1,000, All Def: 500 | All Atk: 1,000, All Def: 500 | ✓ |
| SD5 (reuse) | All Org: 1,000, All Atk: 1,000 | All Org: 1,000, All Atk: 2,000 | ✓ |

---

## 6. "Separate System" Justification — Rewritten

### Why TechnologySystem Extension is Correct

1. **Data Overlap:** 5 unique existing techs (7 node mappings, 35% of nodes) are already in TechnologySystem. A separate system would duplicate these entries or require complex sync.

2. **Prerequisite Graph Unity:** Doctrine nodes depend on non-Doctrine techs (GPS, AI, Radar, Cyber, Precision Ammo, Satellites). TechnologySystem already manages this graph. A separate system would need to query TechnologySystem for prereq status anyway.

3. **Effect Application:** All doctrine effects are multiplicative stat modifiers — exactly what TechnologySystem.Modifiers does. WarSystem, SeaZoneSystem, SpaceSystem already read from TechnologySystem.GetModifiers().

4. **Save/Load:** Doctrine research state = subset of researched tech IDs. TechnologySystem.SaveData already serializes all researched techs. No new DTO needed.

4. **UI Consistency:** ResearchPanel filters by Category. Adding "Doctrine" category filter is one-line change. DoctrinePanel can reuse ResearchPanel's tree rendering logic.

5. **Testing:** `--tech-test` already validates tech tree. Add `--doctrine-test` as subset filter.

**If separate system were created anyway:**
- Duplicate prerequisite validation logic
- Duplicate effect stacking/cap logic  
- Duplicate save/load serialization
- New integration points: TechnologySystem → DoctrineSystem sync
- Two UI systems for same conceptual thing (research)

**Conclusion:** The overlap (5 existing techs + shared prereqs + shared effect system) makes separate system an anti-pattern. Extend TechnologySystem.

---

## 7. XP & Tatbikat (Exercise) System — TechnologySystem Integration

Doctrine proficiency ("XP") and exercise-driven readiness ("Tatbikat") will live in **TechnologySystem** as lightweight extensions:

- **DoctrineXP:** Dictionary\<string, int\> per country, keyed by tree ID (Land/Naval/Air/Strategic). Gained via exercises, combat, exercises. Saved in TechnologySystem.SaveData as `DoctrineXP` field.
- **Exercise System:** New `ExerciseSystem.cs` (thin wrapper) schedules exercises via TimeTempoSystem agenda actions. Exercises grant DoctrineXP and temporary readiness bonuses. 
- **Save/Load:** Both integrate via TechnologySystem's existing GetSaveData/LoadSaveData — no new DTOs, just extend the existing TechnologySaveData DTO with `Dictionary<string, int> DoctrineXP` and `List<ExerciseRecord> ExerciseHistory`.
- **Readiness Bonus:** Applied in WarSystem/SeaZoneSystem as multiplicative modifier from TechnologySystem.GetModifiers() at runtime.

---

## 8. Unverified External References

| Reference | Status | Action |
|---|---|---|
| HoI4 Land Doctrine tree (5 branches, 5 levels) | **UNVERIFIED** | No web search performed |
| HoI4 Naval Doctrine tree | **UNVERIFIED** | No web search performed |
| HoI4 Air Doctrine tree | **UNVERIFIED** | No web search performed |
| Vic3 Military Tech Tree | **UNVERIFIED** | No web search performed |
| CK3 Military Innovations | **UNVERIFIED** | No web search performed |
| US Joint Publication 3-0 (Joint Operations) | **UNVERIFIED** | Public domain — not verified |
| NATO AJP-01 Allied Joint Doctrine | **UNVERIFIED** | Not verified |

**Note:** All doctrine tree designs in this proposal are **original designs** inspired by modern military theory, not direct ports from any game. HoI4/Vic3/CK3 references listed for context only.

---

## 9. Test Commands

| Command | Status | Implementation |
|---|---|---|
| `--war-test` | EXISTING | WarSystem integration test |
| `--doctrine-test` | **TO IMPLEMENT** | Validates all 4 trees unlock, prereqs, effects |
| `--doctrine-test --save-load-test` | **TO IMPLEMENT** | A==B determinism for doctrine state |
| `--naval-doctrine-test` | **TO IMPLEMENT** | Naval tree specific |
| `--air-doctrine-test` | **TO IMPLEMENT** | Air tree specific |
| `--strategic-doctrine-test` | **TO IMPLEMENT** | Strategic tree specific |

---

## 10. Files to Create/Modify

### New Tech Entries (13) → `Data/scenarios/modern_world/technologies.json`
- Naval: ND1–ND5 (5)
- Air: AD1, AD2, AD3, AD5 (4) — AD4 reuses precision_strike_doctrine
- Strategic: SD1–SD4 (4) — SD5 reuses multi_domain_operations

### TechnologySystem.cs Modifications
- Add `GetDoctrineTechs()` filter
- Add `GetDoctrineTreeProgress(treeId)` helper
- Add `DoctrineXP` field to SaveData DTO
- Ensure Modifiers caps enforced per category

### New Systems
- `ExerciseSystem.cs` — schedules exercises via TimeTempo agenda, grants DoctrineXP

### New UI
- `DoctrinePanel.cs` — 4-tree layout, reads from TechnologySystem

### Test Hook
- `GameManager.RunDoctrineTest()` — validates trees, effects, save/load

---

*End of Revised Proposal v2.1*