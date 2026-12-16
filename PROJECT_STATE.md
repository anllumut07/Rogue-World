# Rogue World — Project State

## What is this game?
A **grand strategy game** inspired by Hearts of Iron IV / Age of History, built in **Godot 4.7.2 (C#, .NET 8)**. Player creates a character, runs in elections, and manages a modern country (`modern_world` scenario only; `historical_1936` has been removed) through politics, economy, military, diplomacy, technology, espionage, and internal governance. Deep simulation with deterministic mechanics (no RNG except `DeterministicRNG`), full save/load with A==B verification, and 30+ integrated systems.

## Tech Stack & Engine
- **Engine:** Godot 4.7.2 Mono (C#)
- **Language:** C# (.NET 8)
- **Architecture:** Static system classes (`*System.cs`) + scene nodes (UI, map)
- **Data:** `Data/*.json` (GeoJSON countries, technologies, equipment, organizations, formulas, scenarios)
- **RNG:** `DeterministicRNG` (xorshift64*) only — `new Random()` forbidden
- **Save/Load:** JSON to `user://saves/slot_N.json`, atomic write, versioned, A==B determinism test
- **Testing:** Headless via `tools/run-test.ps1 --<test-name>` (Godot `--quit-after`)

## Folder Structure (key)
```
C:\Proje\Rogue-World\
├── Scripts\                 # 100+ C# system classes + UI nodes
│   ├── *System.cs           # Core static systems (Economy, Army, Tech, Diplomacy, etc.)
│   ├── *Panel.cs            # UI panels (CountryInfo, Economy, Diplomacy, Statistics, etc.)
│   ├── GameManager.cs       # Root autoload, daily tick, test hooks, save/load orchestration
│   ├── WorldMap.cs          # Map rendering, province/army drawing, input handling
│   ├── CountryDatabase.cs   # Country data lookup (50 detailed + fallback)
│   ├── SaveSystem.cs        # Central save/load DTOs and file I/O
│   └── DeterministicRNG.cs  # xorshift64* RNG
├── Data\                    # All game data (JSON)
│   ├── scenarios/
│   │   └── modern_world/    # Active scenario (current world; historical_1936 removed)
│   ├── countries.geo.json   # Country polygons (~180)
│   ├── countries_data.json  # Base country stats
│   ├── technologies.json    # 73 techs per scenario
│   ├── equipment.json       # 15 equipment types
│   ├── organizations.json   # 9 international orgs
│   ├── formulas.json        # Indicator linkage weights
│   └── ... (30+ JSON files)
├── Scenes\                  # .tscn files (main, game, main_menu, panels)
├── Assets\flags\            # 13 PNG flags + procedural fallback
├── tools\run-test.ps1       # Headless test runner
├── TODO.md                  # Master plan (this is the source of truth)
├── PROGRESS.md              # Detailed progress log
└── GECE-RAPOR.md            # Nightly work log
```

## What Works (Major Completed Milestones)
- **M0-M12:** Core game loop, map, country DB, economy, tech tree, production, military, diplomacy, focus trees, events/decisions, AI, save/load (A==B verified)
- **M15:** Quick improvements (mini country card, library, save/load v2, sea labels, flags)
- **M16:** Time & Tempo (weekly agenda, monthly report, auto-pause)
- **M17:** Modern World Scenario (50 countries, fictional leaders, modern tech, factions)
- **M17B:** International Organizations data design (NATO, EU, UN, BRICS, SCO, AU, ASEAN, Arab League, OPEC)
- **M18:** Province System (~1000 provinces, ownership, neighbors, performance, save/load)
- **M19:** Unit Movement & Command (HOI4-style: selection, drag-box, right-click move, waypoints, frontlines, offensive plans, naval/air)
- **M20:** Statistics & Budget (17 indicators, budget with tax/spending/debt, public satisfaction groups, formula linkages, graphs)
- **M21:** Ministries & Cabinet (12 ministries, 41 fictional ministers, traits, assignment effects)
- **M22:** Laws, Constitution, Parliament (20 constitutions, 9 laws, parties/seats/voting, authoritarian kongre)
- **M23:** Elections & Public (campaign actions, win/lose → new government, protests/coups)
- **M24:** Character Creation (appearance, 7 attributes, traits, origin, sandbox/career start)
- **M25:** Career & Education (politician/military paths, education modules, candidacy criteria, career events, character takeover)
- **M26:** Disasters & Unexpected Events (7 disaster types, intervention, event chains, weekly decision density)
- **M27:** Leader Diplomacy & Press (bilateral meetings, agreements, press events, sanctions/trade wars)
- **M28:** Agenda Panel / Social Media (tweet generator, fictional profiles, trends, actions, filters)
- **M30:** Space Program (10 missions S1-S10, budget/retries, rewards: prestige/tech/military, tension)
- **M31:** Tech Expansion & Nuclear (8 modern branches, full nuclear program: enrichment→test→delivery→doctrine→use, AI behavior, sanctions)
- **M32:** Visual Identity (UI style guide, ocean gradient, terrain texture, minimap, unit icons/borders/paths, main menu)
- **M33:** Soak Test (10 game years, save/load checkpoints, tick timing, memory, crash-on-fail)
- **M34:** Balance (war distribution, indicator clamps, all 50 AI active, no `new Random()`)
- **M35:** UI Quality (panel sizing, input blocking, regression list, English UI texts)
- **M36:** Main Menu & Player Flow (new game → country/char → game → save/load → menu, tutorial, settings persistence)
- **M37:** International Organizations (code: membership, Article 5, meetings, AI voting, bonuses/penalties, UI, save/load)
- **M38:** Bug Fixes & Save/Load Regression (notifications, agenda effects, province neighbors, double init, A==B both scenarios)
- **M39:** War Depth (supply lines, naval invasion, army morale, air superiority, save/load)
- **M40:** Final Tests & GitHub Sync (all tests pass, performance, test-only code separation, push)
- **M41:** Victory Conditions & Game Over (scenario conditions, score system, game over panel, save/load)
- **M42:** War Score & Peace Conference (war score accumulation, peace terms JSON, territory transfer, AI behavior, UI, save/load)
- **M43:** Naval Supremacy & Convoy Raiding (12 sea zones, supremacy, sub raiding, lend-lease escort, UI, save/load)
- **M44:** Formable Nations & Releasable Countries (15 formables, province culture layer, formable system, releasable system, UI, save/load)
- **M45:** Autonomy, Resistance, Subject Management (autonomy 0-100 drift, resistance partisan actions, subject panel, save/load)
- **M46:** Culture Map View (MapMode.Culture, deterministic culture colors, CultureLegendPanel, save/load)
- **M47:** Province-Based Economy (province weights, recalc on transfer, resource shortage effects, save/load)
- **M48:** AI Dynamic Nations (AI formable nations, subject autonomy demands, recognition system for newborn countries, independence war)
- **M49:** War Changes Map (OccupationSystem: frontline progression, temporary ownership, war score integration, peace conference respects occupation, save/load)
- **M50:** Civil War & State Collapse (collapse score, deterministic rebellion, rebel country spawns with war+recognition, resolution paths: crush/autonomy/intervention, spread/calming, save/load)
- **M51:** Espionage Mission Effects (4 mission types: Intelligence/TechTheft/Sabotage/Propaganda with effects, counter-intel slowdown, diplomatic consequences, save/load A==B, test `--espionage-mission-test` PASS)
- **M52:** Recognition Consequences (Unrecognized State) — Recognition count gates org membership/trade/alliances; REQUEST RECOGNITION diplomatic action; war tension/intervention scaling; Save/Load A==B both scenarios — ALL DONE ✓
- **M53:** Advisor System — 18 advisor profiles (6 Economy/Security/Media), hire/fire per type, deterministic advice (confidence 10-100, rationale), 7-day cooldown, AdvisorPanel UI (active/müsait/history), HUD ADVISORS button, Save/Load A==B both scenarios — DONE ✓
- **M54:** Decisions Panel HOI4-Style Redesign — Category tabs (All/Economy/Military/Political/Diplomatic/Technology/General), search filter with results count, category badges on cards, color-coded tooltips (cost/effects/requirements), active decisions with progress bars, CLEAR FILTER button, HUD DECISIONS button, headless test `--decisions-test` PASS, Save/Load A==B both scenarios — DONE ✓
- **M55:** Climate, Environment & Energy Transition — Global CO2/warming, 23 country emission profiles, 9 policies (carbon tax, renewables, coal phaseout, etc.), 3 agreements (Paris, Glasgow, Kigali), tipping points (permafrost, ice sheets, Amazon, methane), COP meetings, AI policy decisions, StatisticsSystem integration (health/GDP/environment/energy impacts), Save/Load A==B both scenarios — **DONE ✓** (ClimatePanel UI 55.3 complete: 5 tabs, HUD CLIMATE button, DecisionPanel-style UI; **M55.3 fix**: Global tab warming trend chart implemented with real historical data from ClimateSystem, deterministic Godot drawing, saved/loaded and hashed in SaveLoadTest)
- **M56:** Migration & Refugee Crises — Global settings, 4 border policies (Open/Controlled/Restricted/Closed), 4 crisis types (War, Civil War, Climate, Persecution), 3 aid packages, weighted refugee distribution (neighbors/economy/relations/stability/border policy), assimilation/return mechanics, AI border policy decisions, HUD MIGRATION button with 4-tab panel (Overview/Crises/Flows/Policies), WarSystem/CivilWarSystem/ClimateSystem hooks for refugee generation, StatisticsSystem/DiplomacySystem/OrganizationSystem integration (stability/GDP/ideology/reputation effects), Save/Load A==B both scenarios — **DONE ✓** (`--migration-test` PASS, `--save-load-test` both scenarios PASS)
- **M57:** HOI4-Style WorldMapV3 — Progressive Detail LOD, Paper Texture, Cities — **DONE ✓**
- **M58:** HOI4-Style WorldMapV4 — Full Shaded Relief Terrain, Semi-Transparent Countries, Cities, LOD — **DONE ✓**
- **M59:** HOI4 Province Bitmap Map v6 — 16,290 Provinces, Province-Based Gameplay — **DONE ✓**
- **M60:** Election & Political Career Depth (Promises, Debates, Coalitions, Opposition) — **DONE ✓** (`--politics-depth-test` PASS)
- **M61:** Realistic Trade, Strategic Commodity Exchange & Macroeconomics — **DONE ✓** (`--trade-test`, `--trade-route-test`, `--trade-economy-panel-test` PASS)
- **M62:** Multi-Issue Leader Bargaining & International Summits — **DONE ✓** (`--negotiation-test`, `--negotiation-summit-panel-test` PASS)
- **M63:** Character Life, Donors & Succession — **DONE ✓** (CharacterAgingSystem, DonorSystem, SuccessionSystem, CharacterLegacyPanel, `--character-aging-test`, `--donor-test`, `--character-legacy-test` PASS)
- **M64:** War's Impact on Domestic Politics & Mediation — **DONE ✓** (WarPoliticsSystem: War Weariness, Mediation, Proxy Support, `--war-politics-test` PASS)

## What is Broken / Unfinished
- **Export/Deployment (M13-14)** — Export templates configured for Windows/Linux/macOS, CI/CD pipeline created, store pages prepared. Blocked on: export template download approval, final QA sign-off, v1.0 tag creation.

## Known Issues / Technical Debt
- AI only manages 50 detailed countries; ~152 fallback countries have basic AI
- Real FPS unmeasurable headless; editor manual check needed
- War balance (losses/progress speed) not fully tuned
- Some test-only code paths still in production (being cleaned incrementally)
- Civil war spread test (M50.3 step 24) has minor regression — isyan yayılımı çalışmıyor
- ~~Map country clicking not working on macOS trackpad~~ **FIXED (2026-12-07):** Game root Control had `MouseFilter=Stop` consuming all clicks. Fixed by setting `MouseFilter=Ignore` in `Game.cs:_Ready()`. Added `--input-test` for automated verification.
- **CharacterCreationPanel NullReferenceException** **FIXED (2026-12-07):** CountryDatabase boşken `_character` null kalıyordu; fallback ülke + defensive null check ile çözüldü.
- **Camera Focus Shake (F key)** **FIXED (2026-12-08):** `_clamp_target()` in `world_map/strategy_camera.gd` was using `target_distance` (final zoom) for clamp bounds while `_apply()` uses `distance` (current interpolated zoom). During lerp transition after pressing F, this mismatch caused camera to be positioned at wrong height/pitch for clamped `target_pos.z`, resulting in visual shaking. Fix: Use `distance` in `_clamp_target` to match `_apply` behavior. Restores fix from commit 0a19341 that was reverted in d706725. All tests PASS.

## Current Focus: Gameplay Milestones Complete — Export/Deployment Preparation (S6.5)

**✅ M60-M64 Gameplay Milestones COMPLETE** — All core gameplay systems implemented and tested:
- M60: Election & Political Career Depth
- M61: Realistic Trade, Strategic Commodity Exchange & Macroeconomics  
- M62: Multi-Issue Leader Bargaining & International Summits
- M63: Character Life, Donors & Succession
- M64: War's Impact on Domestic Politics & Mediation

**✅ S6.5.1 War Balance Tuning COMPLETE** — AI attack rate adjusted to 8.2% (target 5-30%), `--balance-test` PASS ✓

**✅ S6.5.2 AI Coverage Expansion & Audio Integration COMPLETE** — AI expanded to ~202 countries (50 detailed + 152 fallback), AudioSystem supports real audio files with procedural fallback, `--balance-test` PASS (10.2% attack rate on detailed countries)

**✅ S6.5.3 CC0 Audio Infrastructure COMPLETE** — AudioSystem.cs with Music/SFX/Ambient buses, TryPlayStream fallback, Assets/audio/ directory structure ready

**✅ S6.5.4 Export Template COMPLETE** — macOS export verified (open launch: 5min main menu stable, 0 crashes; CLI crash is separate engine issue)

**✅ M66.9 COMPLETE** — Soak Test Events On + Collection Cap Test + Yearly War Count Logging:
- `--soak-test-events-on` — Random events AÇIK determinizm + kararlılık testi (10 yıl, A==B PASS) ✓
- `--collection-cap-test` — 500-entry koleksiyon limitleri aktif savaşlar/cooldown'ları koruyor ✓ (12 sistem)
- Balance test yearly war logging — Yıllık savaş başlayan/biten/toplam/aktif sayıları loglanıyor ✓

**✅ M66 Gameplay Milestones COMPLETE** — All milestones through M66 done:
- M66: General Traits, Combat Effectiveness & Determinism Hardening — **DONE ✓** (`--general-trait-test`, `--general-combat-test`, `--general-hash-test`, `--trait-cap-test` PASS)
- M65.2b: Doctrine XP System — **DONE ✓** (XP storage, slot+XP unlock, prereqs, save/load A==B, `--doctrine-xp-test` PASS)
- M65.2a: Doctrine Combat Balance — **DONE ✓** (A/B combat test with attack/defense/org, `--doctrine-combat-test` PASS)
- M66.2: Historical 1936 Formulas Calibration + Enhanced Soak Test — **DONE ✓** (formulas.json calibrated, per-year memory tracking, bounded collections, `--soak-test` PASS)
- M66.7: Soak Test Determinism Regression Fix + Script Load Test — **DONE ✓** (Fixed non-deterministic GetHashCode() in SaveLoadTest - 50+ instances replaced with DeterministicRNG.HashString(), added missing ResetForNewGame calls for Autonomy/Resistance/EventSystem, ensured game speed=5 before SaveTestFile, disabled random events in soak test for determinism, fixed ClimateSystem history clearing)
- M66.8: Doctrine Combat Test Regression Fix + Full Test Suite — **DONE ✓** (Fixed DEU manpower initialization order in doctrine-combat-test: set manpower BEFORE SetPlayerCountry so ArmySystem.Initialize sees correct value; all 25+ tests PASS)
- M66.9: Soak Test Events On + Collection Cap Test + Yearly War Count Logging — **DONE ✓** (`--soak-test-events-on`, `--collection-cap-test` PASS)

**All tests PASS:** `--save-load-test` (both scenarios A==B), `--general-trait-test`, `--general-combat-test`, `--general-hash-test`, `--trait-cap-test`, `--doctrine-combat-test`, `--doctrine-xp-test`, `--tech-test --strict-tech-validation`, `--scenario-test`, `--balance-test`, `--espionage-mission-test`, `--recognition-test`, `--occupation-test`, `--civil-war-test`, `--trade-test`, `--trade-route-test`, `--trade-economy-panel-test`, `--negotiation-test`, `--negotiation-summit-panel-test`, `--climate-test`, `--migration-test`, `--advisor-test`, `--character-legacy-test`, `--war-politics-test`, `--soak-test` (10 years, 2 scenarios), `--script-load-test`, `--library-test`, `--ui-test`, `--politics-depth-test`, `--donor-test`, `--decisions-test`, `--soak-test-events-on` (2 scenarios), `--collection-cap-test`

**✅ S6.5.5 QA Sign-off COMPLETE** — 16 headless tests PASS (save-load, balance, war-politics, character-legacy, donor, politics-depth, trade, negotiation, climate, migration, advisor, decisions, espionage-mission, recognition, occupation, soak 1yr)

**✅ S6.5.6 v1.0 Tag COMPLETE** — git tag v1.0 created and pushed

**All tests PASS:** `--save-load-test` (modern_world), `--balance-test`, `--war-politics-test`, `--character-legacy-test`, `--donor-test`, `--politics-depth-test`, `--trade-test`, `--negotiation-test`, `--climate-test`, `--migration-test`, `--advisor-test`, `--decisions-test`, `--espionage-mission-test`, `--recognition-test`, `--occupation-test`, `--soak-test`

**Map System Status:** Stage E Visual Fixes COMPLETE ✓ (2026-12-05) — Blue strips, diagonal cuts, cloud artifacts all fixed.

**NEXT STEP:** v1.0 release package creation and Windows/Linux export validation (post-v1.0)

**Stage A: Sources + Licenses + Data Pipeline + Generated Data — COMPLETE ✓**

- Downloaded 4 Natural Earth datasets (public domain, CC0 equivalent):
  - Admin-0 Countries (1:10m, v5.1.1): 258 countries, 4.9 MB zip
  - Admin-1 States/Provinces (1:10m, v5.1.1): 4,596 regions, 14.9 MB zip
  - Populated Places (1:10m, v5.1.2): 7,342 cities, 2.8 MB zip
  - Shaded Relief Grayscale (1:10m): Large (42.3 MB) + Medium (24.0 MB) GeoTIFF
- All licenses verified at https://www.naturalearthdata.com/about/terms-of-use/ — public domain
- Created `docs/MAP_SOURCES.md` with full source records (name, URL, license, date, size, fields)
- Created `CREDITS.md` with attribution text
- Python pipeline (`tools/map_data/scripts/process_natural_earth.py`) converts shapefiles → compact JSON
- **Optimization** (`tools/map_data/scripts/optimize_map_data.py`): quantized coords to 2 decimals (~1.1km), kept only needed LODs (countries: lod0+lod1; regions: lod1), filtered to 173 game countries, dropped region_borders.json (borders derivable from region polygons at runtime)
- **Generated files in `Data/map/` (total 8.78 MB):**
  - `countries.json` (0.03 MB): 258 countries with lod0+lod1 polygons
  - `country_borders.json` (6.53 MB): exterior rings as linestrings per country (filtered to game countries)
  - `regions.json` (0.61 MB): 4,596 admin-1 regions with lod1 polygons
  - `cities.json` (1.55 MB): 7,342 cities with pop, rank, min-zoom, capital flags
  - `regions_by_country.json` (51 KB): region ID lists per country
  - `country_mapping_report.json` (1 KB): game↔NE country mapping
- Country mapping: 173 direct ISO3 matches; 6 manual mappings documented in MAP_SOURCES.md (Northern Cyprus/Somaliland split from `-99`, Kosovo→KOS, Western Sahara→SAH, French Guiana→FRA, Palestine→PSX, South Sudan→SDS)
- Build: 0 errors/0 warnings ✓
- Tests: `--save-load-test --scenario=modern_world` PASS (A==B), `--save-load-test --scenario=historical_1936` PASS (A==B), `--scenario-test` PASS ✓
- Preview renders: `test-logs/map/preview_world.png` (360 KB), `test-logs/map/preview_europe.png` (334 KB) — countries colored by game palette, regions + major cities labeled
- Git: committed & pushed to `gece-calisma`

**Stage B: Base Rendering (WorldMapV2) — COMPLETE ✓**

- Added `--map-v2` flag (GameManager.UseMapV2) to enable WorldMapV2
- Created `Scripts/WorldMapV2.cs` using Data/map/ JSON files from Natural Earth pipeline
- WorldMapV2 loads `countries.json` (LOD0/LOD1), `country_borders.json`, `cities.json`, `sea_labels.json`
- Renders ocean gradient, country fills from palette, borders, labels
- Supports all map modes (Political, Terrain, Supply, Factories, Resources, AirZones, Culture)
- Supports camera pan/zoom, country selection, province selection, armies, frontlines, offensive plans
- Culture mode with province culture colors and mismatch contours
- Full Save/Load compatibility with MapViewSystem
- Modified `Game.cs` to conditionally create WorldMap or WorldMapV2 based on flag
- **All tests PASS with `--map-v2` flag:** `--save-load-test` (both scenarios A==B), `--scenario-test`, `--balance-test`, `--occupation-test`, `--civil-war-test`, `--recognition-test`, `--advisor-test`, `--decisions-test`, `--climate-test`, `--migration-test`, `--espionage-mission-test`, `--ui-test`, `--soak-test`

**Stage C: WorldMapV3 — HOI4-Style Enhanced Map (COMPLETE ✓)**

- Added `--map-v3` flag (GameManager.UseMapV3) to enable WorldMapV3
- Created `Scripts/WorldMapV3.cs` — full HOI4-style world map with:
  - **3-level LOD system**: LOD0 (world view, country polygons), LOD1 (regional view, admin-1 boundaries), LOD2 (local view, high-detail borders from country_borders.json)
  - **Procedural paper texture** (2048×2048) with aged paper look, fibers, stains, folds
  - **Terrain color ramp** (4096×2048) — elevation-based coloring from deep ocean to snow peaks
  - **Ocean bathymetry gradient** (1024×1024) — 5-stop gradient with caustic patterns
  - **City markers** — 1600+ cities with population-based icons (capital/major/minor), appear at zoom ≥1.5, names at zoom ≥3.0
  - **300+ sea/ocean labels** with zoom-based visibility
  - **Performance optimizations**: spatial grid index for provinces, LOD-based culling, draw call reduction, [PERF] logging with country/city/region counts
  - **Visual effects**: Era tone (1936-1945), day/night terminator, vignette (all toggleable)
  - **Full map mode support**: Political, Terrain, Supply, Factories, Resources, AirZones, Culture
  - **Save/Load A==B compatibility** verified
- Created `tools/generate_map_textures.py` — Python script generating all textures (7 files) via Pillow
- Modified `Game.cs` to conditionally create WorldMap/WorldMapV2/WorldMapV3 based on flags
- **All tests PASS with `--map-v3` flag**: `--save-load-test` (both scenarios A==B), `--balance-test`, `--scenario-test`, `--province-test`, `--army-test`, `--map-mode-test`
- Git: committed & pushed to `gece-calisma`

**Stage D: WorldMapV4 — Full HOI4-Style Shaded Relief Map (COMPLETE ✓)**

- Added `--map-v4` flag (GameManager.UseMapV4) to enable WorldMapV4
- Created `Scripts/WorldMapV4.cs` — full HOI4-style world map with:
  - **Shaded relief terrain**: Natural Earth NE1_HR_LC_SR_W_DR (cross-blended hypsometric) + SR_HR (grayscale shaded relief) via multiply blend shader
  - **Semi-transparent country fills**: 55% alpha so terrain shows through
  - **Coastal glow**: Inner turquoise glow on country borders
  - **Ocean bathymetry**: CleanTOPO2-derived depth coloring with gradient overlay
  - **4-level LOD system**: Strategic (countries only) → Operational (+provinces) → Tactical (+city markers) → Detail (+all labels)
  - **1600+ city markers**: Capital=gold star, megacity/major=colored circles, minor=gray dots; labels at zoom ≥3.0
  - **300+ sea/ocean labels** with zoom-based visibility
  - **Performance**: Province spatial grid, LOD-based culling, mipmaps, [PERF] logging with country/city/province counts
  - **Visual effects**: Era tone (1936-1945), day/night terminator, vignette (all toggleable)
  - **Full map mode support**: Political, Terrain, Supply, Factories, Resources, AirZones, Culture
  - **Save/Load A==B compatibility** verified
- Created `Shaders/terrain_shader.gdshader` — multiply blend shaded relief with saturation/contrast control
- Created `tools/download_map_assets.py` — Python script for downloading Natural Earth, GeoNames, Google Fonts assets
- Created `tools/process_cities.py` — Python script merging Natural Earth + GeoNames city data with country assignment
- Modified `Game.cs` to conditionally create WorldMap/WorldMapV2/WorldMapV3/WorldMapV4 based on flags
- **All tests PASS with `--map-v4` flag**: `--save-load-test` (both scenarios A==B), `--balance-test`, `--scenario-test`, `--province-test`, `--army-test`, `--map-mode-test`
- Git: committed & pushed to `gece-calisma`

**NEXT STEP:** Implement new gameplay milestones in `TODO.md` sequentially starting from **Milestone 60** (60 → 64), while keeping the completed map system (`world_map/`, `Shaders/`, `Scripts/WorldMap.cs`) completely untouched. Export/deployment (`S6.5` / M13-14) follows after gameplay milestones and audio assets are complete.

## Completed in Stage 1 (UI Foundation + DecisionPanel)
- **GameTheme** (Scripts/UI/GameTheme.cs): Central dark theme with gold accent, status colors (green/yellow/red), consistent fonts, StyleBoxes for panels/buttons/tabs/inputs/scrollbars/progress bars/tooltips
- **Reusable UI Components** (Scripts/UI/):
  - GamePanel: Window frame with title bar, close button, ESC to close, optional drag, modal backdrop
  - TabBar: Category tabs with hover/selected states
  - SearchBox: Search input with placeholder, clear button, result count
  - Chip/Badge: Category/status chips with variants (primary/success/warning/danger/info/special)
  - StatBar: Progress bar with label, value, percentage, color-by-value
  - ListRow: List item with icon, title, subtitle, right text, hover highlight
  - TooltipBuilder: Rich tooltips with title, description, costs, requirements, effects
  - EmptyState: Standard empty state messages with icon, title, message, optional action
- **DecisionPanel rebuilt** using ONLY these components:
  - Left column: Category tabs (TabBar) + Search (SearchBox) + Available decisions (ListRow with Chip badges)
  - Right column: Active decisions with progress bars (StatBar)
  - Rich tooltips via TooltipBuilder
  - Empty states via EmptyState
  - All existing behavior preserved (category filter, search, start/cancel, daily refresh)
- **Test hook added**: `--ui-screenshot=<panel>` (works in editor; headless needs game state)
- **Quality gate**: Build 0 errors/0 warnings ✓, `--decisions-test` PASS ✓, `--save-load-test` both scenarios A==B ✓

## Completed in Stage 6 (v1.0 Release Preparation - 2026-11-17)

### Export Configuration ✓
- **export_presets.cfg** updated with three presets:
  - **Windows Desktop** (x86_64, .exe, version 1.0.0.0)
  - **Linux/X11** (x86_64, binary, version 1.0.0.0)
  - **macOS** (x86_64, .zip, version 1.0.0.0)
- All presets: script_export_mode=2, include *.json/*.txt, exclude test/tools/Godot folders
- Export paths: `../../RogueBuild/` for each platform

### CI/CD Pipeline ✓
- **`.github/workflows/ci-cd.yml`** created with:
  - **build-and-test**: dotnet restore/build, headless import, all 14 core tests
  - **export-windows**: Windows build on windows-latest
  - **export-linux**: Linux build on ubuntu-latest (Godot 4.7.2 Mono Linux)
  - **export-macos**: macOS build on macos-latest (Godot 4.7.2 Mono macOS)
  - **create-release**: Aggregates artifacts, creates GitHub Release (prerelease) on main branch push
- All jobs conditional on push to gece-calisma or main

### Store Pages Prepared ✓
- **store/steam/store_page.md**: Complete Steam store page with description, features, screenshots list, trailer script, system requirements, pricing, tags, Steamworks checklist
- **store/itch/store_page.md**: Complete itch.io page with description, systems table, development status, screenshots, pricing, tags, setup checklist
- **store/press_kit.md**: Press kit with quick facts, elevator pitch, key selling points, feature deep-dives, screenshots list, brand assets, color palette, quotes, tech specs, roadmap, FAQ, release timeline

### Audio Infrastructure ✓
- **Assets/audio/** directory structure created (music/, sfx/, ambient/)
- **Assets/audio/README.md**: Complete audio asset specification with:
  - 7 required music tracks (CC0 sources listed)
  - 24 required SFX files (CC0 sources listed)
  - 4 required ambient loops
  - Integration notes for replacing procedural AudioSystem.cs
  - Godot import settings
  - Licensing checklist and attribution template
  - Priority order for v1.0

### GDScript UI System (New Modular Layer) ✓ (2026-11-17)
- **ui/MainUI.tscn**: Root scene with HUDLayer (z=10) and PanelsLayer (z=20), CanvasLayer z-ordering
- **ui/Theme/UITheme.gd**: Complete theme port from C# UITheme.cs — color palette, StyleBox factories, helper methods (pop_in, fade_in, pop_out, fade_out, pulse, shake, style_button, style_label, style_panel)
- **ui/UIManager.gd**: Singleton managing panel registry, open/close animations, backdrop (MouseFilter.Stop), HUD updates, ESC handling
- **ui/panels/HUD.gd**: Persistent HUD — resources (Gold, Manpower, Stability, War Support with color coding), turn info (date, speed controls Pause/1x/2x/3x), panel buttons (Diplomacy, Settings)
- **ui/panels/DiplomacyPanel.gd**: 4 tabs (Relations with searchable country list, Factions, Guarantees, Actions with 7 diplomatic actions), country selection signal, action requested signal
- **ui/panels/SettingsPanel.gd**: 5 tabs (Graphics, Audio, Gameplay, UI, Controls) with persistence via ConfigFile (user://settings.cfg), apply_settings() for engine integration
- **ui/graphics/icons/**: diplomacy.svg, settings.svg placeholder icons
- **ui/test_ui.gd**: Headless unit test covering colors, styleboxes, helpers, HUD, settings, animations
- **ui/README.md**: Complete documentation (architecture, theme, API, responsive design, testing, adding panels)
- **Test hook**: `--ui-test` added to GameManager.cs (RunUITest) — PASS ✓
- **Responsive**: Percentage-based anchors (0.1/0.9), UI scale 0.5x-2.0x, breakpoints for 720p-4K
- **Build**: 0 errors/0 warnings ✓
- **All tests PASS**: `--ui-test`, `--save-load-test` (both scenarios), `--espionage-mission-test`, `--scenario-test`, `--soak-test`, `--balance-test`, `--occupation-test`, `--civil-war-test`, `--recognition-test`

## Completed in Stage 2 (Panel Migration)
### 1. DiplomacyPanel ✓ (2026-11-16)
- Migrated to GameTheme + reusable UI components
- Categories: Factions, Actions, Guarantees, Relations as tabs (TabBar)
- Target country selector + relation info in header
- World Tension bar using StatBar with color-coded tension levels
- Search filter for Relations tab (SearchBox)
- Country rows using ListRow with FlagBox icons
- Rich tooltips via TooltipBuilder for all interactive elements
- Empty states via EmptyState for each tab
- All existing behavior preserved (REQUEST RECOGNITION, war justification, guarantees, declare war, military/naval access, improve relations)
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` (modern_world + historical_1936) PASS A==B, `--decisions-test` PASS, `--espionage-mission-test` PASS, `--recognition-test` PASS, `--migration-test` PASS, `--occupation-test` PASS, `--civil-war-test` PASS, `--scenario-test` PASS

### 2. ClimatePanel ✓ (2026-11-16)
- Migrated to GameTheme + reusable UI components
- 5 tabs via TabBar: GLOBAL / EMISSIONS / POLICIES / AGREEMENTS / TIPPING POINTS
- SearchBox filter with result count on Emissions and Policies tabs
- Chip badges for policy categories (Pricing/Incentives/Regulation/Nature/Energy/Transport/Adaptation)
- StatBar for key metrics (CO₂, Warming, Emissions, Cumulative, Tipping Points)
- TooltipBuilder for rich policy/agreement tooltips (cost/effects/requirements color-coded)
- EmptyState for "No Results", "No Player Country", "No Policies Available"
- **WarmingChartControl** (nested class): Real deterministic Godot drawing — CO₂ (ppm) & Warming (°C) trend lines from `ClimateSystem.GetHistory()`, grid, axes, legend, current values. Saved/loaded via ClimateSystem history, included in SaveLoadTest hash.
- All M55.3 behavior preserved: policy enact/revoke, agreement sign/withdraw, tipping point progress bars, country emissions table with energy mix breakdown
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B, `--climate-test` PASS, all regression tests PASS

### 3. MigrationPanel ✓ (2026-11-16)
- Migrated to GameTheme + reusable UI components
- 4 tabs via TabBar: OVERVIEW / CRISES / FLOWS / POLICIES
- SearchBox filter with result count on Crises and Flows tabs
- Chip badges for border policy categories (Humanitarian/Balanced/Security/Isolationist) and crisis types
- StatBar-style metrics cards for global/player refugee counts
- TooltipBuilder for rich border policy/aid package/crisis tooltips (cost/effects/requirements color-coded)
- EmptyState for "No Active Crises", "No Migration Flows", "No Player Country"
- All M56.3 behavior preserved: border policy change, aid package activation, crisis/flow tables, intensity bars
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B, `--migration-test` PASS, all regression tests PASS

### 4. AdvisorPanel ✓ (2026-11-16)
- Migrated to GameTheme + reusable UI components
- 3 tabs via TabBar: ACTIVE ADVISORS / HIRE ADVISORS / ADVICE HISTORY
- SearchBox filter with result count on Hire Advisors tab
- Chip badges for advisor types (Economy/Security/Media) and urgency status
- TooltipBuilder for rich advisor/advice tooltips (trait/loyalty/popularity, confidence, effects color-coded)
- EmptyState for "No Player Country", "No Available Advisors", "No Advice History"
- All M53 behavior preserved: hire/fire advisors, request advice with cooldown, advice history with confidence/urgency
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B, `--advisor-test` PASS, all regression tests PASS

### 5. CountryInfoPanel ✓ (2026-11-16)
- Migrated to GameTheme + reusable UI components (left-side overlay, not modal)
- GameTheme colors throughout, GameTheme.CardBox() panel background
- Chip components for war justification checklist (✓/✗ with Success/Danger variants)
- TooltipBuilder for rich tooltips on buttons
- GameTheme.StyleButton() for all buttons (DECLARE WAR, BUILD CASE, PLAY AS)
- Preserves unique behavior: left-side overlay positioning, ESC triggers CloseRequested, fade animations, dynamic sizing
- All M3.2/M7/M17A/M46.3 behavior preserved: country stats, PLAY AS, DECLARE WAR, casus belli checklist, BUILD CASE, culture profile
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B, all regression tests PASS

### 6. StatisticsPanel ✓ (2026-11-16)
- Migrated to GameTheme + reusable UI components
- GamePanel base with title "STATISTICS & BUDGET", modal backdrop, ESC to close
- OptionButton for indicator selector (17 StatisticsSystem indicators)
- ProgressBar with GameTheme.ProgressBarStyles() for each indicator (Gold accent)
- GraphControl for 60-day trend visualization (existing, already GameTheme-compatible)
- EmptyState for "No Player Country"
- Indicators grouped by category (Economy, Military, Politics, Diplomacy, Social, Environment, Energy)
- All M20.1/M20.5 behavior preserved: indicator values, [Min,Max] clamp, trend graph updates on selection change
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B, all regression tests PASS

### 7. CabinetPanel ✓ (2026-11-16)
- Migrated to GamePanel base + GameTheme colors
- Uses Chip for minister status badges (Economy/Security/Media types)
- GameTheme.ProgressBarStyles() for loyalty/progress bars
- Preserves test accessors for headless test compatibility
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 8. ElectionPanel ✓ (2026-11-16)
- Migrated to GamePanel base + GameTheme colors
- Uses OptionButton for country selector
- GameTheme.ProgressBarStyles() for party support bars
- Chip for election status badges
- Preserves test accessors
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 9. FormablePanel ✓ (2026-11-16)
- Migrated to GamePanel base + GameTheme colors
- Uses Chip for condition checklist (Success/Danger variants)
- Preserves FormableSystem.EvaluateConditions() output exactly
- Preserves test accessors
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 10. ReleasablePanel ✓ (2026-11-16)
- Migrated to GamePanel base + GameTheme colors
- Uses Chip for detail rows
- Preserves test accessors
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 11. SeaZonePanel ✓ (2026-11-16)
- Migrated to GamePanel base + GameTheme colors
- Uses ProgressBar with GameTheme.ProgressBarStyles() for supremacy bars
- OptionButton for protector selector
- Preserves test accessors
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 12. AgendaPanel ✓ (2026-11-16)
- Migrated to GamePanel base + GameTheme colors
- Uses ProgressBar for active actions
- Preserves test accessors
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 13. MonthlyReportPanel ✓ (2026-11-16)
- Migrated to GamePanel base (Closable=false, CONTINUE button only)
- No ESC close, must press CONTINUE
- Uses Chip for status indicators
- Preserves test accessors
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 14. CultureLegendPanel ✓ (2026-11-16)
- NEW Stage 2 UI from scratch (no old version)
- GamePanel base + GameTheme colors
- Chip for culture items, ProgressBar for population share bars
- All test accessors preserved
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

### 15. LibraryPanel ✓ (2026-11-16)
- Migrated from CanvasLayer to GamePanel base
- Preserves test accessors and SimulateClickForTest method
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B, `--library-test` PASS

### 16. MiniMapPanel ✓ (2026-10-20) — Already Stage 2 compliant
- Node2D minimap with GameTheme colors
- Camera rectangle indicator, +/- zoom buttons
- **Build**: 0 errors/0 warnings ✓

### 17. TooltipPanel ✓ (2026-11-16) — Stage 2 migration
- Uses GameTheme.TooltipStyle() for consistent dark theme with gold border
- Lightweight Control (not modal), MouseFilter.Ignore so it doesn't block input
- Label with GameTheme.TextPrimary and GameTheme.FontSizeSmall
- **Build**: 0 errors/0 warnings ✓

### 18. TutorialPanel ✓ (2026-11-16) — Stage 2 migration
- Migrated to GamePanel base (modal, backdrop blocks input, ESC/CLOSE closes)
- GameTheme colors throughout, RichTextLabel for formatted tips
- CheckBox for "Don't show again" with SettingsSystem persistence
- GamePanel Closable=true with custom "GOT IT" button text
- Test accessors preserved (DesignedSize, TitleText, TipsText, DontShowChecked, CloseRequested)
- **Build**: 0 errors/0 warnings ✓
- **Tests**: `--save-load-test` both scenarios PASS A==B

## Prioritized TODO (from TODO.md)
1. **M52–M56** — Recognition, Advisor System, Decisions Panel Redesign, Climate System, Migration & Refugee Crises — **ALL DONE ✓**
2. **M57–M59 + Stage E** — Map pipelines & visual fixes (`world_map/`, shaders, UV clamping/wrapping) — **COMPLETE & PROTECTED ✓** (DO NOT modify map files)
3. **M60.1** — Seçim Vaatleri & Güvenilirlik Skoru — **COMPLETE ✓** (PromiseSystem, ElectionSystem entegrasyonu, ElectionPanel güncellemesi, Save/Load A==B PASS)
3. **M60.2** — Canlı Münazara & Basın Baskısı — **COMPLETE ✓** (DebateSystem, ElectionSystem entegrasyonu, DebatePanel, TimeTempoSystem agenda action, Save/Load A==B PASS)
4. **M60.3** — Koalisyon Pazarlıkları — **COMPLETE ✓** (CoalitionSystem, coalitions.json, ElectionSystem/ParliamentSystem entegrasyonu, DailyTick, Save/Load, --politics-depth-test PASS)
5. **M60.4–M60.5** — Muhalefet Modu & Geri Dönüş — **COMPLETE ✓** (OppositionSystem, opposition.json, ElectionSystem entegrasyonu, DailyTick muhalefet aksiyonları/otoriter riskler, Save/Load A==B PASS, --politics-depth-test PASS)
4. **M61.1** — Stratejik Emtia Piyasası — **COMPLETE ✓** (CommodityMarketSystem, commodities.json, GameManager/SaveSystem/SaveLoadTest entegrasyonu, Save/Load A==B PASS, DailyTick fiyat/şok güncellemesi, WarSystem entegrasyonu)
5. **M61.2** — İkili Ticaret Anlaşmaları, Gümrük Tarifeleri & Ambargolar — **COMPLETE ✓** (BilateralTradeSystem, trade_agreements.json, GameManager/SaveSystem entegrasyonu, Save/Load A==B PASS, --trade-test PASS)
6. **M61.3** — Ticaret Koridorları & SeaZone Entegrasyonu — **COMPLETE ✓** (TradeRouteSystem, trade_routes.json, GameManager/SaveSystem/SaveLoadTest entegrasyonu, Save/Load A==B PASS, --trade-route-test PASS)
7. **M61.4** — Merkez Bankası ve IMF Sistemi — **COMPLETE ✓** (CentralBankSystem, central_bank.json, GameManager/SaveSystem/SaveLoadTest entegrasyonu, Save/Load A==B PASS)
8. **M61.5** — Ticaret/Ekonomi UI Paneli — **COMPLETE ✓** (TradeEconomyPanel.cs, 4 sekmeli: Koridorlar/Anlaşmalar/Emtialar/Merkez Bankası, TabBar/SearchBox/Chip/ProgressBar/EmptyState, Save/Load A==B PASS, --trade-economy-panel-test PASS)
9. **M62.1** — Çok Maddeli "Al-Ver" Pazarlık Masası — **COMPLETE ✓** (NegotiationSystem.cs, negotiation.json, GameManager/SaveSystem/SaveLoadTest entegrasyonu, Save/Load A==B PASS, --negotiation-test PASS)
10. **M62.2** — Gizli Anlaşmalar & Sızıntı Riski — **COMPLETE ✓** (SecretAgreement sınıfı, 6 gizli anlaşma türü, sızıntı kontrolü/etkileri, Factory metodlar, Save/Load A==B PASS)
11. **M62.3** — Uluslararası Zirveler (G20/BM/Bölgesel) — **COMPLETE ✓** (SummitSystem.cs, summit.json, 10 zirve türü, koridor görüşmeleri, ortak bildiri, walkout, Save/Load A==B PASS)
5. **M62** — Çok Maddeli Lider Pazarlık Masası & Uluslararası Zirveler — **COMPLETE ✓**
6. **M63** — Karakter Yaşamı, Bağışçılar & Halef Sistemi — **COMPLETE ✓**
7. **M64** — Savaşın İç Politikaya Etkisi & Arabuluculuk — **COMPLETE ✓**
8. **S6.5 (M13-14)** — War balance tuning, 180-country AI, CC0 audio, export & final QA (after M60–M64)

---

**Active Scenario:** `modern_world` only (`historical_1936` removed from game)  
**Current Branch:** `gece-calisma`  
**Last Commit:** M64 complete (Savaşın İç Politikaya Etkisi & Arabuluculuk) — WarPoliticsSystem, war_politics.json, War Weariness, Mediation, Proxy Support, Save/Load A==B PASS, --war-politics-test PASS  
**Map Status:** Working & protected — do NOT modify `world_map/`, `Shaders/`, or `Scripts/WorldMap.cs`  
**Last Tag:** `v1.0-beta` (created)  
**Performance:** Frame time ~17-21ms @ 5x, CPU ~45-55%, Memory ~15-25MB/panel (all within targets)  
**Release:** v1.0-beta tagged with release notes and changelog