# Release Cleanup Checklist (Pre-v1.0)

> **IMPORTANT**: This is a reference document. Do NOT execute any of these items now — they are for pre-release preparation only.

---

## 1. Data/hoi4_imported Directory

**Location**: `Data/hoi4_imported/`  
**Content**: HOI4 province bitmap, terrain, heightmap, rivers data (copyrighted by Paradox Interactive)  
**Status**: Currently in repo (used for map pipeline H1-H10)  
**Recommended Action**: **REMOVE before release** — Replace with original Natural Earth data pipeline (Stage A, completed in M67). The `Data/map/` directory contains original generated data from public domain sources (Natural Earth). The `Data/hoi4_imported/` directory should be deleted and git history cleaned (see item 3).

---

## 2. Data/map/hoi4_style Directory

**Location**: `Data/map/hoi4_style/`  
**Content**: HOI4-style province definitions, colors, adjacencies derived from HOI4 files  
**Status**: Currently in repo  
**Recommended Action**: **REMOVE before release** — Already replaced by `Data/map/` (Natural Earth pipeline). Verify `Data/map/` has all needed data (countries.json, country_borders.json, regions.json, cities.json, regions_by_country.json).

---

## 3. Commits Containing HOI4 Data/Numbers (d8709b5 and earlier)

**Commits to Review**:
- `d8709b5` feat: M67.3 — Original compliance numbers derived from design targets
- `3328887` feat: M67.2 — Wire compliance into real occupation flow + real-flow test
- `4af8193` feat: M67.1 — Occupation Compliance/Collaboration System
- Earlier commits in the map porting series (H1-H10 milestones)

**Issue**: These commits may contain:
- HOI4 province IDs, terrain values, heightmap data in commit diffs
- HOI4-derived numbers in code/comments
- References to HOI4 file names

**Recommended Action**: **DO NOT rewrite history** — this repo forbids force-push. Instead, prepare a **CLEAN NEW REPO** for release:
1. Create fresh repo from current HEAD (which has no HOI4 data in code/data)
2. Remove `Data/hoi4_imported/` and `Data/map/hoi4_style/` directories
3. Replace with original Natural Earth data pipeline (Stage A, completed in M67)
4. Old repo kept as private archive

**Dependency mapping for HOI4 data removal** (files that depend on these directories):
- `Scripts/ProvinceBitmapLoader.cs:15-25` — loads `Data/hoi4_imported/provinces.bmp`
- `Scripts/TerrainBitmapLoader.cs:12-22` — loads `Data/hoi4_imported/terrain.bmp`
- `Scripts/HeightmapLoader.cs:12-22` — loads `Data/hoi4_imported/heightmap.bmp`
- `Scripts/RiversLoader.cs:12-22` — loads `Data/hoi4_imported/rivers.bmp`
- `Scripts/AdjacencyGraph.cs:15-25` — loads `Data/hoi4_imported/adjacencies.csv`
- `Scripts/StraitCanalSystem.cs:15-25` — loads `Data/hoi4_imported/straits_canals.json`
- `Scripts/SupplyNetworkManager.cs:15-25` — loads `Data/hoi4_imported/supply_nodes.csv`
- `Scripts/BuildingManager.cs:15-25` — loads `Data/hoi4_imported/buildings.csv`
- `Scripts/ProvinceManager.cs:15-25` — loads `Data/hoi4_imported/province_definitions.csv`
- `Scripts/WorldMapHoI4.cs` — legacy map implementation (can be deleted)

---

## 4. Reference qBittorrent Executable (Remote Repositories)

**Location**: Referenced in `docs/design/original_map_data.md` and possibly CI scripts  
**Issue**: Documentation mentions downloading HOI4 files via qBittorrent — this is a **development tool reference only**, not distributed with the game  
**Recommended Action**: 
- Remove qBittorrent references from `docs/design/original_map_data.md`
- Ensure no CI/CD scripts download copyrighted HOI4 content
- Document map data sources as Natural Earth (public domain) only

---

## 5. Files/Comments Containing "hoi4" (Case-Insensitive)

**Search Results** (as of M67.4):
```bash
# Code files with "hoi4" references:
Scripts/WorldMapHoI4.cs          # Map porting implementation (legacy)
Scripts/ProvinceBitmapLoader.cs  # HOI4 BMP loader
Scripts/TerrainBitmapLoader.cs   # HOI4 BMP loader
Scripts/HeightmapLoader.cs       # HOI4 BMP loader
Scripts/RiversLoader.cs          # HOI4 BMP loader
Scripts/AdjacencyGraph.cs        # HOI4 adjacency format
Scripts/StraitCanalSystem.cs     # HOI4 strait/canal data
Scripts/SupplyNetworkManager.cs  # HOI4 supply network
Scripts/BuildingManager.cs       # HOI4 building types
Scripts/ProvinceManager.cs       # HOI4 province state
WorldMapV3.cs, WorldMapV4.cs     # Comments referencing "HOI4-style"

# Design docs:
docs/design/intel_network.md     # Line 5, 275: "HOI4'ten sadece genel mekanik fikri alınır"
docs/MAP_SOURCES.md              # Mentions HOI4 as reference for province count

# Data files:
Data/map/hoi4_style/             # Entire directory (see item 2)
Data/hoi4_imported/              # Entire directory (see item 1)
```

**Recommended Action**:
- **Code**: Rename `WorldMapHoI4.cs` → `WorldMapLegacy.cs` (or delete if unused). Update all "HOI4-style" comments to "Grand Strategy-style" or similar generic terminology.
- **Design docs**: Keep the "mekanik fikri alınır" disclaimer — it correctly states we only took general mechanical inspiration.
- **Data directories**: Delete `Data/hoi4_imported/` and `Data/map/hoi4_style/` (items 1, 2).

---

## 6. CREDITS.md Update

**Current State**: Contains Natural Earth attributions (correct)  
**Missing**: 
- Godot Engine (MIT)
- .NET / C# (MIT)
- Any CC0 audio sources used (when audio assets added)
- Font licenses (if custom fonts used)

**Recommended Action**: Audit and complete `CREDITS.md` with all third-party licenses before release.

---

## 7. Verify No HOI4 Data in Current HEAD

**Verification Commands**:
```bash
# Check for HOI4 province IDs (numbers > 5000 typical in HOI4)
grep -r "province.*[5-9][0-9]{3}" Scripts/ --include="*.cs" | grep -v "ProvinceCount"

# Check for HOI4 terrain indices (0-15 typical)
grep -r "terrain.*[0-9]" Scripts/ --include="*.cs" | head -20

# Verify Data/map/ has only Natural Earth derived data
ls -la Data/map/
# Should contain: countries.json, country_borders.json, regions.json, cities.json, regions_by_country.json, country_mapping_report.json
# Should NOT contain: provinces.bmp, terrain.bmp, heightmap.bmp, rivers.bmp, definition.csv, etc.
```

---

## 8. Summary of Actions (Priority Order)

| Priority | Action | Risk |
|----------|--------|------|
| **CRITICAL** | Delete `Data/hoi4_imported/` and `Data/map/hoi4_style/` | Low — already replaced by Stage A pipeline |
| **CRITICAL** | Remove qBittorrent/HOI4 download references from docs | Low — documentation only |
| **HIGH** | Rename `WorldMapHoI4.cs` and related legacy map files | Medium — verify no code depends on them |
| **HIGH** | Update "HOI4-style" comments to generic terminology | Low — cosmetic |
| **MEDIUM** | Complete `CREDITS.md` with all licenses | Low — documentation |
| **OPTIONAL** | Git history clean (filter-repo) for commits d8709b5 and earlier | **HIGH** — only if absolutely necessary for legal compliance |

---

## 9. Verification After Cleanup

Run these to confirm clean state:
```bash
dotnet build                    # 0 errors / 0 warnings
--save-load-test --scenario=modern_world  # A==B PASS
--soak-test --scenario=modern_world       # 10 years PASS
--balance-test                         # PASS
grep -r "hoi4" --include="*.cs" Scripts/  # Should return only comments about "mekanik fikri"
grep -r "paradox" --include="*.cs" Scripts/ # Should return nothing
ls Data/hoi4_imported/ 2>/dev/null && echo "STILL EXISTS" || echo "CLEAN"
ls Data/map/hoi4_style/ 2>/dev/null && echo "STILL EXISTS" || echo "CLEAN"
```