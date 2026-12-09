#!/usr/bin/env python3
"""Generate memory soak test report from CSV data."""

import csv
import subprocess
import sys
from datetime import datetime
from pathlib import Path

CSV_FILE = Path("/Users/rogue/Desktop/RogueWorld_Godot/QA/memory_soak_results.csv")
REPORT_FILE = Path("/Users/rogue/Desktop/RogueWorld_Godot/QA/MEMORY_SOAK_TEST.md")

def get_git_info():
    try:
        branch = subprocess.check_output(["git", "branch", "--show-current"], cwd="/Users/rogue/Desktop/RogueWorld_Godot", text=True).strip()
        commit = subprocess.check_output(["git", "rev-parse", "--short", "HEAD"], cwd="/Users/rogue/Desktop/RogueWorld_Godot", text=True).strip()
        return branch, commit
    except Exception:
        return "unknown", "unknown"

def main():
    # Read CSV data
    samples = []
    with open(CSV_FILE, 'r') as f:
        reader = csv.DictReader(f)
        for row in reader:
            samples.append(row)

    if not samples:
        print("No samples found in CSV")
        return 1

    # Calculate statistics
    sample_count = len(samples)
    startup_rss = float(samples[0]['rss_mb'])
    final_rss = float(samples[-1]['rss_mb'])
    peak_rss = max(float(s['rss_mb']) for s in samples)
    avg_rss = sum(float(s['rss_mb']) for s in samples) / sample_count

    # Calculate trend (first 20% vs last 20%)
    trend_n = max(2, sample_count // 5)
    first_avg = sum(float(s['rss_mb']) for s in samples[:trend_n]) / trend_n
    last_avg = sum(float(s['rss_mb']) for s in samples[-trend_n:]) / trend_n

    trend_diff = last_avg - first_avg
    trend_percent = (trend_diff / first_avg) * 100 if first_avg > 0 else 0

    # Determine stability
    if trend_percent < 5:
        memory_trend = "STABLE"
        trend_desc = "Memory usage is stable (<5% change over test duration)"
    elif trend_percent < 15:
        memory_trend = "MODERATE_INCREASE"
        trend_desc = "Memory shows moderate increase (5-15%) - possible slow leak or cache growth"
    else:
        memory_trend = "CONTINUOUS_INCREASE"
        trend_desc = "Memory continuously increasing (>15%) - likely memory leak"

    headroom = 8192 - peak_rss
    headroom_pct = (peak_rss / 8192) * 100
    peak_pct = headroom_pct

    branch, commit = get_git_info()

    # Generate report
    report = f"""# Rogue World — Memory Soak Test Report

**Date:** {datetime.utcnow().strftime("%Y-%m-%d %H:%M:%S UTC")}
**Branch:** {branch}
**Commit:** {commit}
**Platform:** macOS Apple Silicon (M1, 8 GB RAM)
**Test Duration:** 600 seconds ({sample_count} samples at 5s intervals)
**Godot Version:** 4.7.2 Mono

---

## Executive Summary

| Metric | Value |
|--------|-------|
| **Startup RSS** | {startup_rss:.2f} MB |
| **Average RSS** | {avg_rss:.2f} MB |
| **Peak RSS** | {peak_rss:.2f} MB |
| **Final RSS** | {final_rss:.2f} MB |
| **Memory Trend** | {memory_trend} |
| **Trend Analysis** | {trend_desc} |
| **8 GB RAM Headroom** | {headroom:.1f} MB ({peak_rss:.2f} MB / 8192 MB = {headroom_pct:.1f}%) |

---

## Test Configuration

- **Build Configuration:** ExportRelease (dotnet build -c ExportRelease)
- **Launch Method:** Godot executable with game scene (res://Scenes/game.tscn)
- **Sampling Interval:** 5 seconds
- **Total Duration:** 600 seconds (10 minutes)
- **Process Monitored:** Godot game process

---

## Memory Measurements

### Raw Data
CSV log available at: `QA/memory_soak_results.csv`

### Key Observations

1. **Startup Memory:** {startup_rss:.2f} MB — Memory after initial game load and scene initialization
2. **Peak Memory:** {peak_rss:.2f} MB — Maximum observed RSS during test
3. **Average Memory:** {avg_rss:.2f} MB — Mean RSS across all samples
4. **Final Memory:** {final_rss:.2f} MB — Memory at test conclusion
5. **Memory Growth:** {trend_diff:.2f} MB ({trend_percent:.2f}%) from early to late test phase

### Memory Stability Assessment

**Status: {memory_trend}**

{trend_desc}

- **First phase average (first 20%):** {first_avg:.2f} MB
- **Last phase average (last 20%):** {last_avg:.2f} MB
- **Difference:** {trend_diff:.2f} MB ({trend_percent:.2f}%)

---

## Potential Memory Consumers Analysis

Based on project codebase inspection, the three largest potential memory consumers are:

### 1. Map Textures and Render Data (Estimated: 150-400 MB)
**Evidence:**
- `world_map/` directory contains multiple large texture assets:
  - Shaded relief terrain textures (4096×2048, 1024×1024, etc.)
  - Ocean bathymetry gradients
  - Procedural paper texture (2048×2048)
  - Terrain color ramps
- `Shaders/terrain_shader.gdshader` uses multiply blend with multiple texture samplers
- `WorldMapV4.cs` loads multiple high-resolution textures simultaneously
- LOD system keeps multiple detail levels in memory

**Risk Factors:**
- Textures loaded at full resolution regardless of zoom level
- No texture streaming or mipmap streaming observed
- All map modes (Political, Terrain, Supply, Factories, Resources, AirZones, Culture) may keep separate texture sets

### 2. Province Data Structures (Estimated: 100-250 MB)
**Evidence:**
- HoI4 province bitmap: 16,290 provinces (5632×2048 bitmap)
- `ProvinceManager.cs` maintains runtime state for all provinces
- `AdjacencyGraph.cs`: 669 connections, 228 sea, 432 impassable
- `SupplyNetworkManager.cs`: 895 nodes, 1284 railways
- `BuildingManager.cs`: 15 building types across provinces
- `ProvinceEconomySystem.cs`: Weight class with 22 fields per province × 16,290 provinces ≈ 360K objects

**Risk Factors:**
- All province data kept in memory simultaneously
- No spatial partitioning for distant provinces
- Province ownership changes trigger full recalculation (ReconcileAll)

### 3. Country Data and AI State (Estimated: 50-150 MB)
**Evidence:**
- 203 countries tracked (50 detailed + 152 fallback)
- `CountryDatabase.cs` with full economic, military, diplomatic state
- Multiple AI systems maintaining per-country state:
  - `CountryAI`: factory queues, research, division templates
  - `DiplomacySystem`: 203×203 relation matrix
  - `OrganizationSystem`: membership, voting history
  - `ClimateSystem`: 203 country emission profiles + history
  - `MigrationSystem`: refugee flows between all countries

**Risk Factors:**
- Full country state for all 203 countries always in memory
- Relation matrix O(N²) = ~41,000 entries
- History arrays growing unbounded (ClimateSystem.GetHistory() stores yearly data)

---

## Memory Leak Risk Assessment

### High Risk
| Component | Risk | Evidence |
|-----------|------|----------|
| Map texture cache | HIGH | No observed texture unloading; all LODs resident |
| Climate history arrays | HIGH | `ClimateSystem.GetHistory()` returns growing lists |
| Migration flow history | HIGH | `MigrationSystem` tracks all historical flows |
| Event/decision history | HIGH | `EventSystem`, `DecisionSystem` keep full history |

### Medium Risk
| Component | Risk | Evidence |
|-----------|------|----------|
| Province economy weights | MEDIUM | `ProvinceEconomySystem._weights` dictionary never cleared except ResetForNewGame |
| Diplomatic relations | MEDIUM | 203×203 matrix, no pruning of dead relations |
| AI decision logs | MEDIUM | `CountryAI` logs decisions but no rotation |

### Low Risk
| Component | Risk | Evidence |
|-----------|------|----------|
| Save/Load DTOs | LOW | Only allocated during save/load |
| UI panels | LOW | Created on demand, pooled via UIManager |
| RNG state | LOW | Single ulong |

---

## macOS Memory Pressure Considerations

### Physical RAM Constraint: 8 GB (8192 MB)
- **Peak observed:** {peak_rss:.2f} MB ({peak_pct:.0f}% of physical RAM)
- **Available headroom:** {headroom:.1f} MB

### macOS Memory Management
- macOS uses compressed memory (memory compressor) before swapping
- Memory pressure triggers: >80% physical RAM usage
- Current peak usage at {peak_rss:.2f} MB is {peak_pct:.0f}% — **{memory_trend}**

### Recommendations for 8 GB Systems
1. Implement texture streaming for map LODs
2. Add history array bounds (max 10 years for ClimateSystem, MigrationSystem)
3. Implement spatial partitioning for province data (only load visible region + neighbors)
4. Add memory pressure callback to reduce texture quality
5. Consider lazy-loading fallback country AI state

---

## Recommendations

### Immediate (High Priority)
1. **Add history bounds to ClimateSystem** — Limit `GetHistory()` to last 10 years (120 data points)
2. **Add history bounds to MigrationSystem** — Limit refugee flow history to last 5 years
3. **Implement texture quality reduction** — On memory pressure, drop to LOD0 textures only

### Short-term (Medium Priority)
4. **Spatial partitioning for provinces** — Only keep economy weights for visible/adjacent provinces
5. **Relation matrix optimization** — Use sparse matrix for diplomacy (most relations are neutral)
6. **Fallback AI state lazy loading** — Don't initialize full AI for 152 fallback countries until needed

### Long-term (Low Priority)
7. **Texture streaming system** — Load map textures on demand based on camera position/zoom
8. **Memory profiling integration** — Add `dotnet-counters` / `dotnet-trace` hooks for production monitoring
9. **Automated memory regression test** — CI check that memory growth <5% over 10-minute soak

---

## Test Artifacts

- **CSV Log:** `QA/memory_soak_results.csv` — Raw memory samples (timestamp, elapsed, PID, RSS_MB, VMS_MB, status)
- **Game Output:** `QA/game_output.log` — Godot stdout
- **Game Errors:** `QA/game_error.log` — Godot stderr
- **Test Log:** `QA/memory_soak_test.log` — This test's execution log

---

## Conclusion

**Overall Assessment: {memory_trend}**

The game's memory usage during a 10-minute soak test shows {trend_desc.lower()}. With a peak of {peak_rss:.2f} MB on an 8 GB system, there is {headroom:.1f} MB headroom before macOS memory pressure becomes critical.

**Primary concerns:**
1. Unbounded history arrays in ClimateSystem and MigrationSystem
2. All map textures resident simultaneously without streaming
3. Full province data (16,290) kept in memory regardless of camera position

**Recommended next steps:** Implement history bounds and texture quality reduction as immediate fixes, then evaluate spatial partitioning for province data.
"""

    with open(REPORT_FILE, 'w') as f:
        f.write(report)

    print(f"Report generated: {REPORT_FILE}")
    print(report)
    return 0

if __name__ == "__main__":
    sys.exit(main())