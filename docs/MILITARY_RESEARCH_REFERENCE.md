# Military Research System -- Reference Documentation

**Version:** 1.1 (Corrected)  
**Date:** 2026-12-11  
**Scenario:** modern_world (start date: 2026-10-15)  
**Tech Era Range:** 1990-2050

---

## 1. Existing Doctrine Technologies in technologies.json

| ID | Name | Era | Cost | Prerequisites | Effects | Modifiers |
|---|---|---|---|---|---|---|
| `airland_battle` | AirLand Battle | 1990 | 150 | -- | +10% Organization | -- |
| `joint_operations` | Joint Operations | 1990 | 150 | -- | +5% Attack | -- |
| `network_centric_warfare` | Network-Centric Warfare | 2000 | 220 | airland_battle, gps_navigation | +10% Organization, +5% Attack | -- |
| `precision_strike_doctrine` | Precision Strike Doctrine | 2000 | 210 | joint_operations, precision_ammunition | +10% Attack | -- |
| `multi_domain_operations` | Multi-Domain Operations | 2020 | 300 | network_centric_warfare, precision_strike_doctrine, artificial_intelligence | +15% Organization, +10% Attack | -- |

**Total existing Doctrine techs:** 5

**Mapping Note:** `joint_operations` moved to Strategic tree (SD1) per its description "unified command of army, navy and air force". `precision_strike_doctrine` and `multi_domain_operations` are Land-only (sharing removed -- single Prerequisites array per tech). Air and Strategic get their own terminal nodes.

---

## 2. Four Doctrine Trees -- 20 Nodes Total

### 2.1 Land Doctrine (5 nodes)
| Node | Proposed ID | Era | Cost (bp) | Maps to Existing | Prerequisites | Effect (bp = 100bp = 1.0x) |
|---|---|---|---|---|---|---|---|
| LD1 | `land_doctrine_maneuver_warfare` | 1990 | 150 | **reuse** `airland_battle` | -- | +10% Org (1000 bp) |
| LD2 | `land_doctrine_combined_arms` | 1990 | 150 | **NEW** (was joint_operations) | LD1 | +5% Attack (500 bp) |
| LD3 | `land_doctrine_networked_maneuver` | 2000 | 220 | **reuse** `network_centric_warfare` | LD2, gps_navigation | +10% Org, +5% Attack (1500 bp) |
| LD4 | `land_doctrine_precision_fires` | 2000 | 210 | **reuse** `precision_strike_doctrine` | LD3, precision_ammunition | +10% Attack (1000 bp) |
| LD5 | `land_doctrine_multi_domain` | 2020 | 300 | **reuse** `multi_domain_operations` | LD4, artificial_intelligence | +15% Org, +10% Attack (2500 bp) |

### 2.2 Naval Doctrine (5 nodes)
| Node | Proposed ID | Era | Cost (bp) | Maps to Existing | Prerequisites | Effect |
|---|---|---|---|---|---|---|---|
| ND1 | `naval_doctrine_fleet_in_being` | 1990 | 150 | **new** | -- | +10% Naval Org |
| ND2 | `naval_doctrine_carrier_groups` | 1990 | 150 | **new** | ND1 | +10% Air Superiority |
| ND3 | `naval_doctrine_networked_fleet` | 2000 | 220 | **new** | ND2, gps_navigation | +10% Naval Org, +5% Naval Attack |
| ND4 | `naval_doctrine_distributed_lethality` | 2000 | 210 | **new** | ND3, precision_ammunition | +10% Naval Attack |
| ND5 | `naval_doctrine_multi_domain_maritime` | 2020 | 300 | **new** | ND4, artificial_intelligence | +15% Naval Org, +10% Naval Attack |

### 2.3 Air Doctrine (5 nodes)
| Node | Proposed ID | Era | Cost (bp) | Maps to Existing | Prerequisites | Effect |
|---|---|---|---|---|---|---|---|
| AD1 | `air_doctrine_air_superiority` | 1990 | 150 | **new** | -- | +10% Air Superiority |
| AD2 | `air_doctrine_strategic_bombing` | 1990 | 150 | **new** | AD1 | +10% Strategic Attack |
| AD3 | `air_doctrine_networked_battlefield` | 2000 | 220 | **new** | AD2, gps_navigation | +10% Air Superiority, +5% Air Attack |
| AD4 | `air_doctrine_precision_strike` | 2000 | 210 | **new** | AD3, precision_ammunition | +10% Air Attack |
| AD5 | `air_doctrine_multi_domain_air` | 2020 | 300 | **new** | AD4, artificial_intelligence | +15% Air Superiority, +10% Air Attack |

### 2.4 Strategic/Joint Doctrine (5 nodes)
| Node | Proposed ID | Era | Cost (bp) | Maps to Existing | Prerequisites | Effect |
|---|---|---|---|---|---|---|---|
| SD1 | `strategic_doctrine_joint_operations` | 1990 | 150 | **reuse** `joint_operations` | -- | +5% All Attack, Unlocks Strategic tree |
| SD2 | `strategic_doctrine_space_superiority` | 2000 | 220 | **new** | SD1, satellite_technology | +10% Space Superiority |
| SD3 | `strategic_doctrine_cyber_dominance` | 2000 | 210 | **new** | SD2, cyber_warfare | +10% Cyber Attack |
| SD4 | `strategic_doctrine_integrated_deterrence` | 2010 | 250 | **new** | SD3, artificial_intelligence | +10% All Attack, +5% All Defense |
| SD5 | `strategic_doctrine_full_spectrum` | 2020 | 300 | **new** | SD4, artificial_intelligence | +15% All Org, +10% All Attack |

---

## 3. Doctrine Node Mapping Summary

| Tree | Node | Status | Existing Tech ID | Notes |
|---|---|---|---|---|---|
| Land | LD1 | REUSE | `airland_battle` | Exact match |
| Land | LD2 | NEW | -- | Was joint_operations (moved to Strategic) |
| Land | LD3 | REUSE | `network_centric_warfare` | Exact match |
| Land | LD4 | REUSE | `precision_strike_doctrine` | Exact match |
| Land | LD5 | REUSE | `multi_domain_operations` | Exact match |
| Naval | ND1 | NEW | -- | No naval doctrine in tech tree |
| Naval | ND2 | NEW | -- | No carrier doctrine in tech tree |
| Naval | ND3 | NEW | -- | No networked fleet in tech tree |
| Naval | ND4 | NEW | -- | No distributed lethality in tech tree |
| Naval | ND5 | NEW | -- | No multi-domain maritime in tech tree |
| Air | AD1 | NEW | -- | No air superiority doctrine in tech tree |
| Air | AD2 | NEW | -- | No strategic bombing doctrine in tech tree |
| Air | AD3 | NEW | -- | No networked air in tech tree |
| Air | AD4 | NEW | -- | Was shared precision_strike (sharing removed) |
| Air | AD5 | NEW | -- | No multi-domain air in tech tree |
| Strategic | SD1 | REUSE | `joint_operations` | Moved from Land LD2 |
| Strategic | SD2 | NEW | -- | Space superiority not in tech tree |
| Strategic | SD3 | NEW | -- | Cyber dominance not in tech tree |
| Strategic | SD4 | NEW | -- | Integrated deterrence not in tech tree |
| Strategic | SD5 | NEW | -- | Was shared multi_domain (sharing removed) |

**Summary:** 5 REUSE (existing), 15 NEW (require new tech entries)

---

## 4. Era & Scenario Configuration

| Parameter | Value |
|---|---|
| **Tech Era Range** | 1990-2050 |
| **Scenario Start Date** | 2026-10-15 |
| **Current Era at Start** | 2026 (falls in 2020 era tier) |
| **Doctrine Tree Availability** | All 4 trees available from 1990 |
| **Final Tier Unlock** | 2020 (Multi-Domain Operations tier) |

---

## 5. Prerequisite Mapping from modern_world/technologies.json

### Cross-Tree Prerequisites
| Target | Prerequisite | Source Tree | Source File |
|---|---|---|---|
| `network_centric_warfare` | `gps_navigation` | Support | technologies.json:119 |
| `network_centric_warfare` | `airland_battle` | Land | technologies.json:770 |
| `precision_strike_doctrine` | `joint_operations` | Land | technologies.json:786 |
| `precision_strike_doctrine` | `precision_ammunition` | Artillery | technologies.json:227 |
| `multi_domain_operations` | `network_centric_warfare` | Land | technologies.json:802 |
| `multi_domain_operations` | `precision_strike_doctrine` | Land | technologies.json:803 |
| `multi_domain_operations` | `artificial_intelligence` | Electronics | technologies.json:708 |
| `mbt_gen4` | `night_vision` | Infantry | technologies.json:315 |
| `stealth_technology` | `modern_radar` | Electronics | technologies.json:389 |
| `fighter_gen5` | `stealth_technology` | Air | technologies.json:434 |
| `fighter_gen5` | `fighter_gen4_5` | Air | technologies.json:435 |
| `integrated_air_defense` | `modern_anti_air` | Artillery | technologies.json:257 |
| `integrated_air_defense` | `networked_battlefield` | Support | technologies.json:258 |
| `active_protection_systems` | `mbt_gen4` | Armor | technologies.json:330 |
| `combat_drones` | `uav_reconnaissance` | Air | technologies.json:451 |
| `aegis_fleet_air_defense` | `modern_destroyer` | Naval | technologies.json:506 |
| `carrier_modernization` | `modern_destroyer` | Naval | technologies.json:521 |
| `ballistic_missile_submarine` | `modern_submarine` | Naval | technologies.json:536 |
| `industrial_automation` | `lean_production` | Industry | technologies.json:598 |
| `additive_manufacturing` | `industrial_automation` | Industry | technologies.json:616 |
| `modern_radar` | `microelectronics` | Electronics | technologies.json:663 |
| `satellite_reconnaissance` | `microelectronics` | Electronics | technologies.json:682 |
| `cyber_warfare` | `microelectronics` | Electronics | technologies.json:699 |
| `cyber_warfare` | `electronic_warfare` | Electronics | technologies.json:700 |
| `artificial_intelligence` | `satellite_reconnaissance` | Electronics | technologies.json:716 |
| `artificial_intelligence` | `cyber_warfare` | Electronics | technologies.json:717 |
| `quantum_computing` | `artificial_intelligence` | Electronics | technologies.json:734 |
| `satellite_technology` | `rocketry` | Space | technologies.json:838 |
| `space_flight` | `satellite_technology` | Space | technologies.json:851 |
| `lunar_mission` | `space_flight` | Space | technologies.json:864 |
| `mars_mission` | `lunar_mission` | Space | technologies.json:877 |
| `cyber_offensive_operations` | `cyber_warfare` | Cyber | technologies.json:890 |
| `autonomous_weapons` | `artificial_intelligence` | AI | technologies.json:907 |
| `unmanned_ground_vehicles` | `combat_drones` | Unmanned | technologies.json:924 |
| `ballistic_missiles` | `cruise_missiles` | Missiles | technologies.json:956 |
| `hypersonic_glide_vehicles` | `ballistic_missiles` | Hypersonic | technologies.json:973 |
| `theater_missile_defense` | `integrated_air_defense` | Missile Defense | technologies.json:990 |
| `battery_technology` | `solar_power` | Renewable Energy | technologies.json:1022 |
| `nuclear_weapon_design` | `nuclear_reactor` | Nuclear | technologies.json:1101 |
| `nuclear_testing` | `nuclear_weapon_design` | Nuclear | technologies.json:1112 |
| `strategic_bomber` | `nuclear_testing` | Nuclear | technologies.json:1123 |
| `icbm_technology` | `nuclear_testing` | Nuclear | technologies.json:1134 |
| `slbm_technology` | `icbm_technology` | Nuclear | technologies.json:1145 |
| `nuclear_doctrine` | `slbm_technology` | Nuclear | technologies.json:1156 |

**Note:** All prerequisites sourced from `Data/scenarios/modern_world/technologies.json` only. No historical_1936 data referenced.

---

## 6. Effect Standardization -- Unified Units

**Conversion:** 10,000 bp = 1.0x multiplier = 100%  
**Formula:** `effect_value = bp / 10000`  
**Stacking:** Multiplicative integer arithmetic: `result = (a * b) / 10000`

### Effect Cap Table
| Effect Type | Cap (bp) | Cap (%) | Notes |
|---|---|---|---|
| Organization | 3000 | 30% | Per doctrine tree |
| Attack (Land/Naval/Air) | 5000 | 50% | Per domain |
| Defense (Land/Naval/Air) | 5000 | 50% | Per domain |
| Air Superiority | 4000 | 40% | |
| Naval Organization | 3000 | 30% | |
| Strategic Attack | 3000 | 30% | |
| Space Superiority | 2000 | 20% | |
| Cyber Attack | 2000 | 20% | |
| All Attack / All Defense | 2500 | 25% | Strategic tree only |

### Node Effect Assignments (bp values)

| Node | Effects (bp) | Total | Within Cap? |
|---|---|---|---|
| LD1 | Org: 1000 | 1000 | Yes (10% < 30%) |
| LD2 | Land Attack: 500 | 500 | Yes (5% < 50%) |
| LD3 | Org: 1000, Land Attack: 500 | 1500 | Yes (20% Org, 10% Atk) |
| LD4 | Land Attack: 1000 | 1000 | Yes (15% < 50%) |
| LD5 | Org: 500, Land Attack: 1000 | 1500 | Yes (25% Org, 25% Atk) |
| ND1 | Naval Org: 1000 | 1000 | Yes |
| ND2 | Air Sup: 1000 | 1000 | Yes |
| ND3 | Naval Org: 1000, Naval Atk: 500 | 1500 | Yes |
| ND4 | Naval Atk: 1000 | 1000 | Yes |
| ND5 | Naval Org: 1000, Naval Atk: 1000 | 2000 | Yes |
| AD1 | Air Sup: 1000 | 1000 | Yes |
| AD2 | Strat Atk: 1000 | 1000 | Yes |
| AD3 | Air Sup: 1000, Air Atk: 500 | 1500 | Yes |
| AD4 | Air Atk: 1000 | 1000 | Yes |
| AD5 | Air Sup: 1500, Air Atk: 1000 | 2500 | Yes |
| SD1 | -- (unlock only) | 0 | N/A |
| SD2 | Space Sup: 1000 | 1000 | Yes |
| SD3 | Cyber Atk: 1000 | 1000 | Yes |
| SD4 | All Atk: 1000, All Def: 500 | 1500 | Yes |
| SD5 | All Org: 1500, All Atk: 1000 | 2500 | Yes |

**Cap Verification -- Per Tree Totals:**
| Tree | Stat | Total bp | Cap bp | Cap % | Status |
|---|---|---|---|---|---|
| Land | Org | 1000+1000+500 = 2,500 | 3,000 | 30% | Yes (25%) |
| Land | Land Atk | 500+500+1000+1000 = 3,000 | 5,000 | 50% | Yes (30%) |
| Naval | Naval Org | 1000+1000+1000 = 3,000 | 3,000 | 30% | Yes (at cap) |
| Naval | Naval Atk | 500+1000+1000 = 2,500 | 5,000 | 50% | Yes (25%) |
| Air | Air Sup | 1000+1000+1500 = 3,500 | 4,000 | 40% | Yes (35%) |
| Air | Air Atk | 500+1000+1000 = 2,500 | 5,000 | 50% | Yes (25%) |
| Strategic | All Atk | 500+1000+1000 = 2,500 | 2,500 | 25% | Yes (at cap) |
| Strategic | All Def | 500 | 2,500 | 25% | Yes (5%) |
| Strategic | All Org | 1,500 | 2,500 | 25% | Yes (15%) |
| Strategic | Space Sup | 1,000 | 2,000 | 20% | Yes (10%) |
| Strategic | Cyber Atk | 1,000 | 2,000 | 20% | Yes (10%) |

**Stacking Rule:** All doctrine effects stack multiplicatively via integer arithmetic: `combined = (a * b) / 10000` where 10000 = 1.0x base; caps enforced per effect category at application point in consuming systems.

---

## 7. Effects Requiring New Hooks

| Effect | Status | Required Hook |
|---|---|---|
| `friendly_fire_reduction` | REMOVED | Not implemented -- would need combat resolution hook |
| `unlocks_nuclear_doctrine` | NEW | TechnologySystem unlock flag |
| `unlocks_space_superiority` | NEW | TechnologySystem unlock flag |
| `unlocks_cyber_operations` | NEW | TechnologySystem unlock flag |
| `unlocks_naval_doctrine` | NEW | TechnologySystem unlock flag |
| `unlocks_air_doctrine` | NEW | TechnologySystem unlock flag |

**Note:** `friendly_fire_reduction` removed from proposal -- no existing combat hook supports it. If needed, new hook in `WarSystem.ResolveCombatDay()`.

---

## 8. Test Commands

| Test | Status | Command |
|---|---|---|
| War Test | EXISTING | `--war-test` |
| Doctrine Tree Test | NEW | `--doctrine-test` (to implement) |
| Doctrine Save/Load | NEW | `--doctrine-test --save-load-test` (to implement) |
| Naval Doctrine Test | NEW | `--naval-doctrine-test` (to implement) |
| Air Doctrine Test | NEW | `--air-doctrine-test` (to implement) |
| Strategic Doctrine Test | NEW | `--strategic-doctrine-test` (to implement) |

---

## 9. Unverified External References

| Reference | Source | Status |
|---|---|---|
| HoI4 land doctrine tree structure | Paradox Wiki / Game files | **UNVERIFIED** -- No web search performed |
| HoI4 naval doctrine tree structure | Paradox Wiki / Game files | **UNVERIFIED** |
| HoI4 air doctrine tree structure | Paradox Wiki / Game files | **UNVERIFIED** |
| Vic3 military tech tree | Paradox Wiki / Game files | **UNVERIFIED** |
| CK3 military innovations | Paradox Wiki / Game files | **UNVERIFIED** |
| US DoD Joint Publication 3-0 | Public domain | **UNVERIFIED** |
| NATO Allied Joint Doctrine | NATO public docs | **UNVERIFIED** |

**Action Required:** If web search tool available, verify above. Otherwise mark as "unverified" in proposal.

---

## 10. Implementation Checklist

- [ ] Add 15 new doctrine tech entries to `technologies.json`
- [ ] Extend `TechnologySystem.cs` with doctrine support (NOT separate DoctrineSystem)
  - [ ] Add `GetDoctrineTechs()` filter
  - [ ] Add `GetDoctrineTreeProgress(treeId)` helper
  - [ ] Add `DoctrineXP` field to SaveData DTO
  - [ ] Ensure Modifiers caps enforced per category
  - [ ] Add 4 parallel doctrine research slots (`DoctrineSlots = 4`)
- [ ] Create `ExerciseSystem.cs` -- schedules exercises via TimeTempo agenda, grants DoctrineXP
- [ ] Add doctrine tree UI panel (`DoctrinePanel.cs`) -- 4-tree layout, reads from TechnologySystem
- [ ] Implement effect stacking with caps (multiplicative, integer arithmetic)
- [ ] Add prerequisites validation
- [ ] Implement `--doctrine-test` hook in GameManager
- [ ] Verify Save/Load A==B determinism
- [ ] Update `SaveLoadTest.BuildSummaryCore()` with doctrine hash

---

*End of Reference Document*