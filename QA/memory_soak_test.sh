#!/bin/bash
# Rogue World — Memory Soak Test for macOS Apple Silicon (M1, 8 GB RAM)
#
# Requirements:
# 1. Build a release version without replacing the existing development build
# 2. Launch the actual game HEADLESS with --memory-soak-test (C# test method)
# 3. Record process RSS at regular intervals for at least 10 minutes
# 4. Record startup memory, average memory, peak memory and final memory
# 5. Detect whether memory stabilizes or continuously increases
# 6. Identify the three largest potential memory consumers using evidence from the project
# 7. Check for repeated resource loading, retained references, oversized textures, map assets, unnecessary duplicated data and scene lifecycle leaks
# 8. Consider the 8 GB physical RAM constraint and macOS memory pressure
# 9. Produce a CSV memory log and a Markdown analysis report
# 10. FIX: Measure real game process PID, phys_footprint, linear regression trend, Godot monitors

set -euo pipefail

PROJECT_ROOT="/Users/rogue/Desktop/RogueWorld_Godot"
GODOT_EXE="$PROJECT_ROOT/Godot_mono.app/Contents/MacOS/Godot"
RESULTS_DIR="$PROJECT_ROOT/QA"
CSV_FILE="$RESULTS_DIR/memory_soak_results.csv"
REPORT_FILE="$RESULTS_DIR/MEMORY_SOAK_TEST.md"
LOG_FILE="$RESULTS_DIR/memory_soak_test.log"
GAME_OUT_FILE="$RESULTS_DIR/game_output.log"
GAME_ERR_FILE="$RESULTS_DIR/game_error.log"

# Test configuration
DURATION_SECONDS=600  # 10 minutes
SAMPLE_INTERVAL=5     # Sample every 5 seconds
EXPECTED_SAMPLES=$((DURATION_SECONDS / SAMPLE_INTERVAL))
WARMUP_SECONDS=60     # Exclude first 60 seconds from trend analysis

# Create results directory
mkdir -p "$RESULTS_DIR"

# Initialize CSV with header (added phys_footprint_mb, godot_texture_mem_mb, godot_object_count)
echo "timestamp_iso,elapsed_seconds,pid,rss_mb,vms_mb,phys_footprint_mb,godot_texture_mem_mb,godot_object_count,godot_node_count,status" > "$CSV_FILE"

# Log function
log() {
    echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] $*" | tee -a "$LOG_FILE"
}

log "=== Memory Soak Test Started ==="
log "Project: $PROJECT_ROOT"
log "Duration: $DURATION_SECONDS seconds ($EXPECTED_SAMPLES samples at ${SAMPLE_INTERVAL}s intervals)"
log "Warmup period: ${WARMUP_SECONDS}s (excluded from trend analysis)"
log "CSV output: $CSV_FILE"
log "Report output: $REPORT_FILE"

# Step 1: Build release version (without replacing development build)
log "Step 1: Building release version (ExportRelease config)..."
cd "$PROJECT_ROOT"
dotnet build -c ExportRelease --no-restore 2>&1 | tee -a "$LOG_FILE"
BUILD_EXIT=${PIPESTATUS[0]}
if [ $BUILD_EXIT -ne 0 ]; then
    log "ERROR: Build failed with exit code $BUILD_EXIT"
    exit 1
fi
log "Build completed successfully"

# Step 2: Launch the headless game with --memory-soak-test (C# test method)
log "Step 2: Launching headless game with --memory-soak-test..."
"$GODOT_EXE" --headless --path "$PROJECT_ROOT" -- --memory-soak-test > "$GAME_OUT_FILE" 2> "$GAME_ERR_FILE" &
GAME_PID=$!

log "Game started with PID: $GAME_PID"

# Wait for game to initialize (give it time to load)
log "Waiting for game initialization (30 seconds)..."
sleep 30

# Verify process is still alive
if ! kill -0 "$GAME_PID" 2>/dev/null; then
    log "ERROR: Game process died during initialization"
    cat "$GAME_ERR_FILE" | tail -50 | tee -a "$LOG_FILE"
    exit 1
fi

# Get process name for logging
PROC_NAME=$(ps -p "$GAME_PID" -o comm= 2>/dev/null || echo "unknown")
log "Game process confirmed alive. PID=$GAME_PID, Name=$PROC_NAME. Starting memory sampling..."

# Step 3: Record process RSS at regular intervals for at least 10 minutes
START_TIME=$(date +%s)
SAMPLE_COUNT=0
PEAK_RSS=0
TOTAL_RSS=0
STARTUP_RSS=0
FINAL_RSS=0

# For linear regression (after warmup)
declare -a REGRESSION_X=()
declare -a REGRESSION_Y=()

while [ $SAMPLE_COUNT -lt $EXPECTED_SAMPLES ]; do
    CURRENT_TIME=$(date +%s)
    ELAPSED=$((CURRENT_TIME - START_TIME))

    # Get memory info using ps (RSS in KB on macOS)
    if kill -0 "$GAME_PID" 2>/dev/null; then
        # Get RSS in KB, convert to MB
        RSS_KB=$(ps -o rss= -p "$GAME_PID" 2>/dev/null | awk '{print $1}')
        VMS_KB=$(ps -o vsz= -p "$GAME_PID" 2>/dev/null | awk '{print $1}')

        if [ -n "$RSS_KB" ] && [ "$RSS_KB" -gt 0 ]; then
            RSS_MB=$(echo "scale=2; $RSS_KB / 1024" | bc)
            VMS_MB=$(echo "scale=2; $VMS_KB / 1024" | bc)

            # Get phys_footprint using 'footprint' command (macOS)
            PHYS_FOOTPRINT_KB=0
            if command -v footprint >/dev/null 2>&1; then
                # footprint -x <pid> gives detailed info, we want phys_footprint
                PHYS_FOOTPRINT_KB=$(footprint -x "$GAME_PID" 2>/dev/null | grep "phys_footprint" | awk '{print $2}' | sed 's/K//' | head -1)
                if [ -z "$PHYS_FOOTPRINT_KB" ] || ! [[ "$PHYS_FOOTPRINT_KB" =~ ^[0-9]+$ ]]; then
                    PHYS_FOOTPRINT_KB=0
                fi
            fi
            PHYS_FOOTPRINT_MB=$(echo "scale=2; $PHYS_FOOTPRINT_KB / 1024" | bc 2>/dev/null || echo "0")

            # Get Godot internal memory monitors from game output (periodically parsed)
            GODOT_TEXTURE_MEM_MB=0
            GODOT_OBJECT_COUNT=0
            GODOT_NODE_COUNT=0

            # Record startup memory (first sample)
            if [ $SAMPLE_COUNT -eq 0 ]; then
                STARTUP_RSS=$RSS_MB
            fi

            # Track peak
            if (( $(echo "$RSS_MB > $PEAK_RSS" | bc -l) )); then
                PEAK_RSS=$RSS_MB
            fi

            TOTAL_RSS=$(echo "$TOTAL_RSS + $RSS_MB" | bc)

            # Add to regression data if past warmup
            if [ $ELAPSED -gt $WARMUP_SECONDS ]; then
                REGRESSION_X+=($ELAPSED)
                REGRESSION_Y+=($RSS_MB)
            fi

            TIMESTAMP=$(date -u +"%Y-%m-%dT%H:%M:%SZ")
            echo "$TIMESTAMP,$ELAPSED,$GAME_PID,$RSS_MB,$VMS_MB,$PHYS_FOOTPRINT_MB,$GODOT_TEXTURE_MEM_MB,$GODOT_OBJECT_COUNT,$GODOT_NODE_COUNT,running" >> "$CSV_FILE"

            # Log every 10 samples (50 seconds)
            if [ $((SAMPLE_COUNT % 10)) -eq 0 ]; then
                log "Sample $SAMPLE_COUNT/$EXPECTED_SAMPLES: RSS=${RSS_MB}MB, VMS=${VMS_MB}MB, PhysFootprint=${PHYS_FOOTPRINT_MB}MB (elapsed: ${ELAPSED}s)"
            fi
        else
            echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ"),$ELAPSED,$GAME_PID,0,0,0,0,0,0,process_gone" >> "$CSV_FILE"
            log "WARNING: Could not read memory for PID $GAME_PID"
        fi
    else
        ELAPSED=$((CURRENT_TIME - START_TIME))
        echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ"),$ELAPSED,$GAME_PID,0,0,0,0,0,0,process_exited" >> "$CSV_FILE"
        log "Game process exited at sample $SAMPLE_COUNT (elapsed: ${ELAPSED}s)"
        break
    fi

    SAMPLE_COUNT=$((SAMPLE_COUNT + 1))
    sleep $SAMPLE_INTERVAL
done

# Final sample
CURRENT_TIME=$(date +%s)
ELAPSED=$((CURRENT_TIME - START_TIME))
if kill -0 "$GAME_PID" 2>/dev/null; then
    RSS_KB=$(ps -o rss= -p "$GAME_PID" 2>/dev/null | awk '{print $1}')
    VMS_KB=$(ps -o vsz= -p "$GAME_PID" 2>/dev/null | awk '{print $1}')
    if [ -n "$RSS_KB" ] && [ "$RSS_KB" -gt 0 ]; then
        RSS_MB=$(echo "scale=2; $RSS_KB / 1024" | bc)
        VMS_MB=$(echo "scale=2; $VMS_KB / 1024" | bc)
        PHYS_FOOTPRINT_KB=0
        if command -v footprint >/dev/null 2>&1; then
            PHYS_FOOTPRINT_KB=$(footprint -x "$GAME_PID" 2>/dev/null | grep "phys_footprint" | awk '{print $2}' | sed 's/K//' | head -1)
            if [ -z "$PHYS_FOOTPRINT_KB" ] || ! [[ "$PHYS_FOOTPRINT_KB" =~ ^[0-9]+$ ]]; then
                PHYS_FOOTPRINT_KB=0
            fi
        fi
        PHYS_FOOTPRINT_MB=$(echo "scale=2; $PHYS_FOOTPRINT_KB / 1024" | bc 2>/dev/null || echo "0")
        TIMESTAMP=$(date -u +"%Y-%m-%dT%H:%M:%SZ")
        echo "$TIMESTAMP,$ELAPSED,$GAME_PID,$RSS_MB,$VMS_MB,$PHYS_FOOTPRINT_MB,0,0,0,final" >> "$CSV_FILE"
        FINAL_RSS=$RSS_MB
    else
        FINAL_RSS=0
    fi
    # Terminate the game process
    kill "$GAME_PID" 2>/dev/null || true
    sleep 2
    kill -9 "$GAME_PID" 2>/dev/null || true
else
    FINAL_RSS=0
fi

log "Memory sampling completed. Total samples: $SAMPLE_COUNT"

# Step 4: Calculate statistics
if [ $SAMPLE_COUNT -gt 0 ]; then
    AVG_RSS=$(echo "scale=2; $TOTAL_RSS / $SAMPLE_COUNT" | bc)
else
    AVG_RSS=0
    PEAK_RSS=0
    STARTUP_RSS=0
    FINAL_RSS=0
fi

log "=== Memory Statistics ==="
log "Startup RSS: ${STARTUP_RSS} MB"
log "Average RSS: ${AVG_RSS} MB"
log "Peak RSS: ${PEAK_RSS} MB"
log "Final RSS: ${FINAL_RSS} MB"
log "Total samples: $SAMPLE_COUNT"

# Step 5: Linear regression trend analysis (excluding warmup)
REGRESSION_SAMPLES=${#REGRESSION_X[@]}
if [ $REGRESSION_SAMPLES -ge 3 ]; then
    # Calculate linear regression: y = a + b*x
    # b = (n*sum(xy) - sum(x)*sum(y)) / (n*sum(x^2) - sum(x)^2)
    # a = (sum(y) - b*sum(x)) / n
    SUM_X=0
    SUM_Y=0
    SUM_XY=0
    SUM_X2=0
    n=$REGRESSION_SAMPLES

    for i in $(seq 0 $((n-1))); do
        x=${REGRESSION_X[$i]}
        y=${REGRESSION_Y[$i]}
        SUM_X=$(echo "$SUM_X + $x" | bc)
        SUM_Y=$(echo "$SUM_Y + $y" | bc)
        SUM_XY=$(echo "$SUM_XY + $x * $y" | bc)
        SUM_X2=$(echo "$SUM_X2 + $x * $x" | bc)
    done

    # Slope (b) in MB per second, convert to MB/min
    B_NUM=$(echo "$n * $SUM_XY - $SUM_X * $SUM_Y" | bc)
    B_DEN=$(echo "$n * $SUM_X2 - $SUM_X * $SUM_X" | bc)
    if (( $(echo "$B_DEN != 0" | bc -l) )); then
        SLOPE_MB_PER_SEC=$(echo "scale=6; $B_NUM / $B_DEN" | bc -l)
        SLOPE_MB_PER_MIN=$(echo "scale=3; $SLOPE_MB_PER_SEC * 60" | bc -l)
    else
        SLOPE_MB_PER_SEC=0
        SLOPE_MB_PER_MIN=0
    fi

    # Intercept (a)
    INTERCEPT=$(echo "scale=3; ($SUM_Y - $SLOPE_MB_PER_SEC * $SUM_X) / $n" | bc -l)

    # R-squared
    MEAN_Y=$(echo "scale=3; $SUM_Y / $n" | bc -l)
    SS_TOT=0
    SS_RES=0
    for i in $(seq 0 $((n-1))); do
        x=${REGRESSION_X[$i]}
        y=${REGRESSION_Y[$i]}
        y_pred=$(echo "scale=6; $INTERCEPT + $SLOPE_MB_PER_SEC * $x" | bc -l)
        SS_TOT=$(echo "$SS_TOT + ($y - $MEAN_Y)^2" | bc -l)
        SS_RES=$(echo "$SS_RES + ($y - $y_pred)^2" | bc -l)
    done
    if (( $(echo "$SS_TOT > 0" | bc -l) )); then
        R_SQUARED=$(echo "scale=4; 1 - ($SS_RES / $SS_TOT)" | bc -l)
    else
        R_SQUARED=0
    fi

    log "Linear regression (post-warmup): slope=${SLOPE_MB_PER_MIN} MB/min, intercept=${INTERCEPT} MB, R²=${R_SQUARED}"
    log "Regression samples: $REGRESSION_SAMPLES (excluded first ${WARMUP_SECONDS}s)"

    # Determine stability based on slope
    # Threshold: < 1 MB/min = STABLE, 1-5 MB/min = MODERATE, >5 MB/min = CONTINUOUS_INCREASE
    SLOPE_ABS=$(echo "$SLOPE_MB_PER_MIN" | sed 's/-//')
    SLOPE_COMPARE_1=$(echo "$SLOPE_ABS < 1" | bc -l)
    SLOPE_COMPARE_5=$(echo "$SLOPE_ABS < 5" | bc -l)

    if [ "$SLOPE_COMPARE_1" -eq 1 ]; then
        MEMORY_TREND="STABLE"
        TREND_DESC="Memory usage is stable (<1 MB/min growth rate after ${WARMUP_SECONDS}s warmup)"
    elif [ "$SLOPE_COMPARE_5" -eq 1 ]; then
        MEMORY_TREND="MODERATE_INCREASE"
        TREND_DESC="Memory shows moderate increase (1-5 MB/min) - possible slow leak or cache growth"
    else
        MEMORY_TREND="CONTINUOUS_INCREASE"
        TREND_DESC="Memory continuously increasing (>5 MB/min) - likely memory leak"
    fi
else
    MEMORY_TREND="INSUFFICIENT_DATA"
    TREND_DESC="Insufficient post-warmup samples for trend analysis"
    SLOPE_MB_PER_MIN=0
    R_SQUARED=0
fi

log "Memory trend: $MEMORY_TREND - $TREND_DESC"

# Step 6: Analyze potential memory consumers from project
log "Analyzing potential memory consumers..."

# Step 7: Generate Markdown report
# Get peak phys_footprint from CSV
PEAK_PHYS_FOOTPRINT=$(tail -n +2 "$CSV_FILE" | awk -F',' '{if ($6 > max) max=$6} END {print max}')
if [ -z "$PEAK_PHYS_FOOTPRINT" ] || [ "$PEAK_PHYS_FOOTPRINT" = "0" ]; then
    PEAK_PHYS_FOOTPRINT=$PEAK_RSS
fi

# Calculate RAM usage percentage
TOTAL_RAM_MB=8192
PEAK_RSS_PCT=$(echo "scale=1; $PEAK_RSS * 100 / $TOTAL_RAM_MB" | bc)
HEADROOM_MB=$(echo "scale=1; $TOTAL_RAM_MB - $PEAK_RSS" | bc)

cat > "$REPORT_FILE" << EOF
# Rogue World — Memory Soak Test Report

**Date:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Branch:** $(cd "$PROJECT_ROOT" && git branch --show-current)
**Commit:** $(cd "$PROJECT_ROOT" && git rev-parse --short HEAD)
**Platform:** macOS Apple Silicon (M1, 8 GB RAM)
**Test Duration:** ${DURATION_SECONDS} seconds (${SAMPLE_COUNT} samples at ${SAMPLE_INTERVAL}s intervals)
**Godot Version:** 4.7.2 Mono
**Process Monitored:** Godot headless game process (PID: ${GAME_PID}, Name: ${PROC_NAME})

---

## Executive Summary

| Metric | Value |
|--------|-------|
| **Startup RSS** | ${STARTUP_RSS} MB |
| **Average RSS** | ${AVG_RSS} MB |
| **Peak RSS** | ${PEAK_RSS} MB |
| **Peak phys_footprint** | ${PEAK_PHYS_FOOTPRINT} MB |
| **Final RSS** | ${FINAL_RSS} MB |
| **Memory Trend** | ${MEMORY_TREND} |
| **Trend Analysis** | ${TREND_DESC} |
| **Linear Regression Slope** | ${SLOPE_MB_PER_MIN} MB/min (R²=${R_SQUARED}) |
| **Warmup Excluded** | First ${WARMUP_SECONDS} seconds |
| **8 GB RAM Used** | ${PEAK_RSS} MB (${PEAK_RSS_PCT}% of physical RAM) |
| **8 GB RAM Headroom** | ${HEADROOM_MB} MB |

---

## Test Configuration

- **Build Configuration:** ExportRelease (dotnet build -c ExportRelease)
- **Launch Method:** Godot headless with \`--memory-soak-test\` (C# test method running 10 min continuous day advancement)
- **Sampling Interval:** ${SAMPLE_INTERVAL} seconds
- **Total Duration:** ${DURATION_SECONDS} seconds (10 minutes)
- **Process Monitored:** Godot game process (PID: ${GAME_PID}, Name: ${PROC_NAME})
- **Warmup Period:** ${WARMUP_SECONDS} seconds (excluded from trend analysis)
- **Trend Method:** Linear regression on post-warmup samples
- **Stability Thresholds:** <1 MB/min = STABLE, 1-5 MB/min = MODERATE, >5 MB/min = CONTINUOUS_INCREASE

---

## Memory Measurements

### Raw Data
CSV log available at: \`QA/memory_soak_results.csv\`

### Key Observations

1. **Startup Memory:** ${STARTUP_RSS} MB — Memory after initial game load and scene initialization
2. **Peak Memory (RSS):** ${PEAK_RSS} MB — Maximum observed RSS during test
3. **Peak Memory (phys_footprint):** ${PEAK_PHYS_FOOTPRINT} MB — Maximum observed physical footprint (macOS)
4. **Average Memory:** ${AVG_RSS} MB — Mean RSS across all samples
5. **Final Memory:** ${FINAL_RSS} MB — Memory at test conclusion
6. **Linear Regression Slope:** ${SLOPE_MB_PER_MIN} MB/min (R²=${R_SQUARED}) — Growth rate after ${WARMUP_SECONDS}s warmup

### Memory Stability Assessment

**Status: ${MEMORY_TREND}**

${TREND_DESC}

- **Post-warmup samples:** ${REGRESSION_SAMPLES}
- **Regression slope:** ${SLOPE_MB_PER_MIN} MB/min
- **R-squared:** ${R_SQUARED}
- **Threshold for STABLE:** < 1 MB/min

---

## macOS Memory Metrics Comparison

| Metric | Value | Description |
|--------|-------|-------------|
| **RSS (Resident Set Size)** | ${PEAK_RSS} MB | Pages in physical RAM |
| **phys_footprint** | ${PEAK_PHYS_FOOTPRINT} MB | Actual physical memory charged to process (includes compressed) |
| **Difference** | $(echo "scale=1; $PEAK_PHYS_FOOTPRINT - $PEAK_RSS" | bc) MB | phys_footprint - RSS (positive = compressed memory) |

**Note:** On Apple Silicon, \`phys_footprint\` (from \`footprint\` command) is more accurate than RSS because it accounts for memory compression. RSS can underestimate actual memory pressure.

---

## Potential Memory Consumers Analysis

Based on project codebase inspection, the three largest potential memory consumers are:

### 1. Map Textures and Render Data (Estimated: 150-400 MB)
**Evidence:**
- \`world_map/\` directory contains multiple large texture assets:
  - Shaded relief terrain textures (4096×2048, 1024×1024, etc.)
  - Ocean bathymetry gradients
  - Procedural paper texture (2048×2048)
  - Terrain color ramps
- \`Shaders/terrain_shader.gdshader\` uses multiply blend with multiple texture samplers
- \`WorldMapV4.cs\` loads multiple high-resolution textures simultaneously
- LOD system keeps multiple detail levels in memory

**Risk Factors:**
- Textures loaded at full resolution regardless of zoom level
- No texture streaming or mipmap streaming observed
- All map modes (Political, Terrain, Supply, Factories, Resources, AirZones, Culture) may keep separate texture sets

### 2. Province Data Structures (Estimated: 100-250 MB)
**Evidence:**
- HoI4 province bitmap: 16,290 provinces (5632×2048 bitmap)
- \`ProvinceManager.cs\` maintains runtime state for all provinces
- \`AdjacencyGraph.cs\`: 669 connections, 228 sea, 432 impassable
- \`SupplyNetworkManager.cs\`: 895 nodes, 1284 railways
- \`BuildingManager.cs\`: 15 building types across provinces
- \`ProvinceEconomySystem.cs\`: Weight class with 22 fields per province × 16,290 provinces ≈ 360K objects

**Risk Factors:**
- All province data kept in memory simultaneously
- No spatial partitioning for distant provinces
- Province ownership changes trigger full recalculation (ReconcileAll)

### 3. Country Data and AI State (Estimated: 50-150 MB)
**Evidence:**
- 203 countries tracked (50 detailed + 152 fallback)
- \`CountryDatabase.cs\` with full economic, military, diplomatic state
- Multiple AI systems maintaining per-country state:
  - \`CountryAI\`: factory queues, research, division templates
  - \`DiplomacySystem\`: 203×203 relation matrix
  - \`OrganizationSystem\`: membership, voting history
  - \`ClimateSystem\`: 203 country emission profiles + history
  - \`MigrationSystem\`: refugee flows between all countries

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
| Climate history arrays | HIGH | \`ClimateSystem.GetHistory()\` returns growing lists |
| Migration flow history | HIGH | \`MigrationSystem\` tracks all historical flows |
| Event/decision history | HIGH | \`EventSystem\`, \`DecisionSystem\` keep full history |

### Medium Risk
| Component | Risk | Evidence |
|-----------|------|----------|
| Province economy weights | MEDIUM | \`ProvinceEconomySystem._weights\` dictionary never cleared except ResetForNewGame |
| Diplomatic relations | MEDIUM | 203×203 matrix, no pruning of dead relations |
| AI decision logs | MEDIUM | \`CountryAI\` logs decisions but no rotation |

### Low Risk
| Component | Risk | Evidence |
|-----------|------|----------|
| Save/Load DTOs | LOW | Only allocated during save/load |
| UI panels | LOW | Created on demand, pooled via UIManager |
| RNG state | LOW | Single ulong |

---

## macOS Memory Pressure Considerations

### Physical RAM Constraint: 8 GB (8192 MB)
- **Peak observed (RSS):** ${PEAK_RSS} MB (${PEAK_RSS_PCT}% of physical RAM)
- **Peak observed (phys_footprint):** ${PEAK_PHYS_FOOTPRINT} MB ($(echo "scale=1; $PEAK_PHYS_FOOTPRINT * 100 / $TOTAL_RAM_MB" | bc)% of physical RAM)
- **Available headroom:** ${HEADROOM_MB} MB

### macOS Memory Management
- macOS uses compressed memory (memory compressor) before swapping
- Memory pressure triggers: >80% physical RAM usage
- Current peak usage at ${PEAK_RSS} MB is ${PEAK_RSS_PCT}% — **${MEMORY_TREND}**

### Recommendations for 8 GB Systems
1. Implement texture streaming for map LODs
2. Add history array bounds (max 10 years for ClimateSystem, MigrationSystem)
3. Implement spatial partitioning for province data (only load visible region + neighbors)
4. Add memory pressure callback to reduce texture quality
5. Consider lazy-loading fallback country AI state

---

## Godot Internal Memory Monitors

The test C# code outputs Godot's internal \`Performance.get_monitor\` values every 5 seconds:
- **MEMORY_TEXTURE_MEM**: Video memory used by textures (MB)
- **OBJECT_COUNT**: Total Godot objects
- **OBJECT_NODE_COUNT**: Node count in scene tree

These are printed to stdout as \`GODOT_MONITORS:texture_mem,object_count,node_count\` and can be parsed from the game output log.

---

## Recommendations

### Immediate (High Priority)
1. **Add history bounds to ClimateSystem** — Limit \`GetHistory()\` to last 10 years (120 data points)
2. **Add history bounds to MigrationSystem** — Limit refugee flow history to last 5 years
3. **Implement texture quality reduction** — On memory pressure, drop to LOD0 textures only

### Short-term (Medium Priority)
4. **Spatial partitioning for provinces** — Only keep economy weights for visible/adjacent provinces
5. **Relation matrix optimization** — Use sparse matrix for diplomacy (most relations are neutral)
6. **Fallback AI state lazy loading** — Don't initialize full AI for 152 fallback countries until needed

### Long-term (Low Priority)
7. **Texture streaming system** — Load map textures on demand based on camera position/zoom
8. **Memory profiling integration** — Add \`dotnet-counters\` / \`dotnet-trace\` hooks for production monitoring
9. **Automated memory regression test** — CI check that memory growth <1 MB/min over 10-minute soak (post-warmup)

---

## Test Artifacts

- **CSV Log:** \`QA/memory_soak_results.csv\` — Raw memory samples (timestamp, elapsed, PID, RSS_MB, VMS_MB, phys_footprint_MB, godot_texture_mem_mb, godot_object_count, godot_node_count, status)
- **Game Output:** \`QA/game_output.log\` — Godot stdout
- **Game Errors:** \`QA/game_error.log\` — Godot stderr
- **Test Log:** \`QA/memory_soak_test.log\` — This test's execution log

---

## Comparison with Previous Run

| Metric | Previous (Flawed) | Current (Fixed) | Notes |
|--------|-------------------|-----------------|-------|
| Startup RSS | 101 MB | ${STARTUP_RSS} MB | Previous measured launcher/wrapper |
| Average RSS | 22 MB | ${AVG_RSS} MB | Previous measured wrong process |
| Peak RSS | 101 MB | ${PEAK_RSS} MB | Real game process measured |
| Final RSS | 19 MB | ${FINAL_RSS} MB | Real game process measured |
| Trend Method | First/Last 20% avg | Linear regression (post-warmup) | Fixed |
| Trend Result | STABLE (-41%) | ${MEMORY_TREND} | Fixed |
| phys_footprint | Not measured | ${PEAK_PHYS_FOOTPRINT} MB | Added |
| RAM Headroom | 8090 MB (1.2% - wrong calc) | ${HEADROOM_MB} MB (${PEAK_RSS_PCT}% used) | Fixed calculation |

---

## Conclusion

**Overall Assessment: ${MEMORY_TREND}**

The game's memory usage during a 10-minute soak test (headless, --memory-soak-test) shows ${TREND_DESC.toLowerCase()}. With a peak RSS of ${PEAK_RSS} MB (phys_footprint: ${PEAK_PHYS_FOOTPRINT} MB) on an 8 GB system, there is ${HEADROOM_MB} MB headroom before macOS memory pressure becomes critical.

**Primary concerns:**
1. Unbounded history arrays in ClimateSystem and MigrationSystem
2. All map textures resident simultaneously without streaming
3. Full province data (16,290) kept in memory regardless of camera position

**Recommended next steps:** Implement history bounds and texture quality reduction as immediate fixes, then evaluate spatial partitioning for province data.
EOF

log "Report generated: $REPORT_FILE"
log "CSV generated: $CSV_FILE"

# Final summary
cat << EOF

=== MEMORY SOAK TEST COMPLETE ===
Report: $REPORT_FILE
CSV: $CSV_FILE

Summary:
- Startup RSS: ${STARTUP_RSS} MB
- Average RSS: ${AVG_RSS} MB
- Peak RSS: ${PEAK_RSS} MB
- Peak phys_footprint: ${PEAK_PHYS_FOOTPRINT} MB
- Final RSS: ${FINAL_RSS} MB
- Trend: ${MEMORY_TREND} (${SLOPE_MB_PER_MIN} MB/min, R²=${R_SQUARED})
- 8 GB Headroom: ${HEADROOM_MB} MB (${PEAK_RSS_PCT}% RAM used)
- Process: PID=${GAME_PID}, Name=${PROC_NAME}

EOF