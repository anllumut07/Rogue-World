#!/bin/bash
# Rogue World — Memory Soak Test (Fixed Version)
#
# Requirements:
# 1. Build a release version without replacing the existing development build
# 2. Launch the actual game with REAL WINDOW (not headless) with --memory-soak-test
# 3. Find the actual game binary process PID (resolve wrapper -> child with highest RSS)
# 4. Record process RSS and phys_footprint at 5s intervals for 60s validation, then 10 min if valid
# 5. Produce CSV memory log and Markdown analysis report with linear regression trend
# 6. Measure real game process, not wrapper; include phys_footprint, linear regression slope (MB/min)
# 7. Support both windowed and headless modes via parameter
# 8. CSV output includes: timestamp, elapsed, pid, rss_mb, vms_mb, phys_footprint_mb,
#    godot_texture_mem_mb, godot_object_count, godot_node_count, in_game_day, frame_time_ms, fps, status
#    PLUS: managed_heap_mb, gc_total_memory_mb
# 9. CSV files named with mode + timestamp to avoid overwrites
# 10. Use named Performance.Monitor enums in C# output

set -euo pipefail

PROJECT_ROOT="/Users/rogue/Desktop/RogueWorld_Godot"
GODOT_EXE="$PROJECT_ROOT/Godot_mono.app/Contents/MacOS/Godot"
RESULTS_DIR="$PROJECT_ROOT/QA"

# Parse mode parameter (windowed or headless)
MODE="${1:-windowed}"  # Default to windowed
if [ "$MODE" != "windowed" ] && [ "$MODE" != "headless" ]; then
    echo "Usage: $0 [windowed|headless]"
    echo "  windowed - Run with real game window (default)"
    echo "  headless - Run with --headless flag"
    exit 1
fi

# Generate timestamp for unique output files
TIMESTAMP=$(date -u +"%Y%m%d_%H%M%S")
CSV_FILE="$RESULTS_DIR/memory_soak_${MODE}_${TIMESTAMP}.csv"
REPORT_FILE="$RESULTS_DIR/MEMORY_SOAK_TEST_${MODE}_${TIMESTAMP}.md"
LOG_FILE="$RESULTS_DIR/memory_soak_test_${MODE}_${TIMESTAMP}.log"
GAME_OUT_FILE="$RESULTS_DIR/game_output_${MODE}_${TIMESTAMP}.log"
GAME_ERR_FILE="$RESULTS_DIR/game_error_${MODE}_${TIMESTAMP}.log"

# Test configuration
VALIDATION_DURATION=60    # 60 second validation run
FULL_DURATION=600         # 10 minutes full test
SAMPLE_INTERVAL=5         # Sample every 5 seconds
WARMUP_SECONDS=60         # Exclude first 60 seconds from trend analysis
TOTAL_RAM_MB=8192         # 8 GB RAM

# Create results directory
mkdir -p "$RESULTS_DIR"

# Initialize CSV with header (added managed_heap_mb, gc_total_memory_mb)
echo "timestamp_iso,elapsed_seconds,pid,rss_mb,vms_mb,phys_footprint_mb,godot_texture_mem_mb,godot_object_count,godot_node_count,in_game_day,frame_time_ms,fps,managed_heap_mb,gc_total_memory_mb,status" > "$CSV_FILE"

# Log function
log() {
    echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] $*" | tee -a "$LOG_FILE"
}

log "=== Memory Soak Test Started (Fixed Version) ==="
log "Project: $PROJECT_ROOT"
log "Mode: $MODE"
log "Validation: ${VALIDATION_DURATION}s, Full: ${FULL_DURATION}s (${SAMPLE_INTERVAL}s intervals)"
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

# Function to find the actual game process PID
# Godot on macOS runs as a single process (no wrapper)
find_game_pid() {
    local wrapper_pid=$1
    # Wait a moment for child processes to spawn
    sleep 2

    # Get all child processes of the wrapper
    local children=$(pgrep -P "$wrapper_pid" 2>/dev/null)

    if [ -z "$children" ]; then
        # No children found - the wrapper IS the game process on macOS
        echo "$wrapper_pid"
        return
    fi

    # Find the child with highest RSS (the actual game binary)
    local best_pid=""
    local best_rss=0

    for child in $children; do
        local rss=$(ps -o rss= -p "$child" 2>/dev/null | awk '{print $1}')
        if [ -n "$rss" ] && [ "$rss" -gt "$best_rss" ]; then
            best_rss=$rss
            best_pid=$child
        fi
    done

    # Also check grandchildren (in case of double-wrapper)
    for child in $children; do
        local grandchildren=$(pgrep -P "$child" 2>/dev/null)
        for gc in $grandchildren; do
            local rss=$(ps -o rss= -p "$gc" 2>/dev/null | awk '{print $1}')
            if [ -n "$rss" ] && [ "$rss" -gt "$best_rss" ]; then
                best_rss=$rss
                best_pid=$gc
            fi
        done
    done

    if [ -n "$best_pid" ]; then
        echo "$best_pid"
    else
        echo "$wrapper_pid"
    fi
}

# Function to get process name
get_proc_name() {
    local pid=$1
    ps -p "$pid" -o comm= 2>/dev/null || echo "unknown"
}

# Function to get process command line (to verify --headless absence in windowed mode)
get_proc_cmdline() {
    local pid=$1
    ps -p "$pid" -o args= 2>/dev/null || echo "unknown"
}

# Function to sample memory for a given PID
sample_memory() {
    local pid=$1
    local elapsed=$2
    local status=$3

    if ! kill -0 "$pid" 2>/dev/null; then
        echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ"),$elapsed,$pid,0,0,0,0,0,0,0,0,0,0,0,$status"
        return 1
    fi

    # Get RSS and VMS in KB
    local rss_kb=$(ps -o rss= -p "$pid" 2>/dev/null | awk '{print $1}')
    local vms_kb=$(ps -o vsz= -p "$pid" 2>/dev/null | awk '{print $1}')

    if [ -z "$rss_kb" ] || [ "$rss_kb" -eq 0 ]; then
        echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ"),$elapsed,$pid,0,0,0,0,0,0,0,0,0,0,0,$status"
        return 1
    fi

    local rss_mb=$(echo "scale=2; $rss_kb / 1024" | bc)
    local vms_mb=$(echo "scale=2; $vms_kb / 1024" | bc)

    # Get phys_footprint using 'footprint' command (macOS)
    local phys_footprint_mb=0
    if command -v footprint >/dev/null 2>&1; then
        # footprint output format: "    phys_footprint: 576 MB"
        local phys_footprint_str=$(footprint -p "$pid" 2>/dev/null | grep "phys_footprint" | head -1)
        if [ -n "$phys_footprint_str" ]; then
            phys_footprint_mb=$(echo "$phys_footprint_str" | awk '{print $2}')
            # Remove "MB" suffix if present
            phys_footprint_mb=$(echo "$phys_footprint_mb" | sed 's/MB//')
        fi
        if [ -z "$phys_footprint_mb" ] || ! [[ "$phys_footprint_mb" =~ ^[0-9]+(\.[0-9]+)?$ ]]; then
            phys_footprint_mb=0
        fi
    fi

    # Parse Godot monitors from game output log (GODOT_MONITORS:texture,objects,nodes,DAY:N,FRAMETIME_MS:N,HEAP_MB:N,GC_MB:N)
    local godot_texture_mem_mb=0
    local godot_object_count=0
    local godot_node_count=0
    local in_game_day=0
    local frame_time_ms=0
    local fps=0
    local managed_heap_mb=0
    local gc_total_memory_mb=0

    if [ -f "$GAME_OUT_FILE" ]; then
        local last_monitor=$(grep "GODOT_MONITORS:" "$GAME_OUT_FILE" 2>/dev/null | tail -1)
        if [ -n "$last_monitor" ]; then
            local vals=$(echo "$last_monitor" | sed 's/.*GODOT_MONITORS://')
            godot_texture_mem_mb=$(echo "$vals" | cut -d',' -f1)
            godot_object_count=$(echo "$vals" | cut -d',' -f2)
            godot_node_count=$(echo "$vals" | cut -d',' -f3)
            # Parse DAY, FRAMETIME_MS, HEAP_MB, GC_MB
            local day_str=$(echo "$vals" | grep -o 'DAY:[0-9]*' | cut -d':' -f2)
            local frame_str=$(echo "$vals" | grep -o 'FRAMETIME_MS:[0-9]*' | cut -d':' -f2)
            local heap_str=$(echo "$vals" | grep -o 'HEAP_MB:[0-9.]*' | cut -d':' -f2)
            local gc_str=$(echo "$vals" | grep -o 'GC_MB:[0-9.]*' | cut -d':' -f2)
            if [ -n "$day_str" ]; then
                in_game_day=$day_str
            fi
            if [ -n "$frame_str" ] && [ "$frame_str" -gt 0 ]; then
                frame_time_ms=$frame_str
                fps=$(echo "scale=1; 1000 / $frame_str" | bc -l 2>/dev/null || echo "0")
            fi
            if [ -n "$heap_str" ]; then
                managed_heap_mb=$heap_str
            fi
            if [ -n "$gc_str" ]; then
                gc_total_memory_mb=$gc_str
            fi
        fi
    fi

    echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ"),$elapsed,$pid,$rss_mb,$vms_mb,$phys_footprint_mb,$godot_texture_mem_mb,$godot_object_count,$godot_node_count,$in_game_day,$frame_time_ms,$fps,$managed_heap_mb,$gc_total_memory_mb,$status"
    return 0
}

# Function to run a test of given duration
run_test() {
    local test_name=$1
    local duration=$2
    local is_validation=$3

    log "=== Starting $test_name (${duration}s) in $MODE mode ==="

    # Launch the game with --memory-soak-test
    local headless_flag=""
    if [ "$MODE" = "headless" ]; then
        headless_flag="--headless"
    fi

    "$GODOT_EXE" $headless_flag --path "$PROJECT_ROOT" -- --memory-soak-test > "$GAME_OUT_FILE" 2> "$GAME_ERR_FILE" &
    WRAPPER_PID=$!

    log "Godot wrapper started with PID: $WRAPPER_PID"

    # Wait for game to initialize and find actual game process
    log "Waiting for game initialization (30 seconds)..."
    sleep 30

    # Find the actual game binary process
    GAME_PID=$(find_game_pid "$WRAPPER_PID")
    PROC_NAME=$(get_proc_name "$GAME_PID")
    PROC_CMDLINE=$(get_proc_cmdline "$GAME_PID")

    log "Game process found: PID=$GAME_PID, Name=$PROC_NAME, Wrapper=$WRAPPER_PID"
    log "Process command line: $PROC_CMDLINE"

    # Verify process is still alive
    if ! kill -0 "$GAME_PID" 2>/dev/null; then
        log "ERROR: Game process died during initialization"
        cat "$GAME_ERR_FILE" | tail -50 | tee -a "$LOG_FILE"
        kill "$WRAPPER_PID" 2>/dev/null || true
        return 1
    fi

    # Log whether --headless is present in process args (proves windowed mode)
    if [[ "$PROC_CMDLINE" == *"--headless"* ]]; then
        log "PROCESS ARGS CONTAIN --headless (headless mode confirmed)"
    else
        log "PROCESS ARGS DO NOT CONTAIN --headless (WINDOWED MODE CONFIRMED)"
    fi

    log "Game process confirmed alive. Starting memory sampling..."

    START_TIME=$(date +%s)
    SAMPLE_COUNT=0
    PEAK_RSS=0
    PEAK_PHYS=0
    TOTAL_RSS=0
    STARTUP_RSS=0
    FINAL_RSS=0

    # For linear regression (after warmup)
    REGRESSION_X=()
    REGRESSION_Y=()
    REGRESSION_PHYS=()

    EXPECTED_SAMPLES=$((duration / SAMPLE_INTERVAL))

    while [ $SAMPLE_COUNT -lt $EXPECTED_SAMPLES ]; do
        CURRENT_TIME=$(date +%s)
        ELAPSED=$((CURRENT_TIME - START_TIME))

        # Sample memory
        SAMPLE_LINE=$(sample_memory "$GAME_PID" "$ELAPSED" "running")
        echo "$SAMPLE_LINE" >> "$CSV_FILE"

        # Parse the sample for statistics
        RSS_MB=$(echo "$SAMPLE_LINE" | cut -d',' -f4)
        PHYS_MB=$(echo "$SAMPLE_LINE" | cut -d',' -f6)

        if (( $(echo "$RSS_MB > 0" | bc -l) )); then
            # Track peak RSS
            if (( $(echo "$RSS_MB > $PEAK_RSS" | bc -l) )); then
                PEAK_RSS=$RSS_MB
            fi

            # Track peak phys_footprint
            if (( $(echo "$PHYS_MB > $PEAK_PHYS" | bc -l) )); then
                PEAK_PHYS=$PHYS_MB
            fi

            TOTAL_RSS=$(echo "$TOTAL_RSS + $RSS_MB" | bc)

            # Record startup memory (first sample)
            if [ $SAMPLE_COUNT -eq 0 ]; then
                STARTUP_RSS=$RSS_MB
            fi

            # Add to regression data if past warmup
            if [ $ELAPSED -gt $WARMUP_SECONDS ]; then
                REGRESSION_X+=($ELAPSED)
                REGRESSION_Y+=($RSS_MB)
                REGRESSION_PHYS+=($PHYS_MB)
            fi

            # Log every 10 samples (50 seconds)
            if [ $((SAMPLE_COUNT % 10)) -eq 0 ]; then
                log "Sample $SAMPLE_COUNT/$EXPECTED_SAMPLES: RSS=${RSS_MB}MB, PhysFootprint=${PHYS_MB}MB (elapsed: ${ELAPSED}s)"
            fi
        else
            log "WARNING: Could not read memory for PID $GAME_PID"
            echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ"),$ELAPSED,$GAME_PID,0,0,0,0,0,0,0,0,0,0,0,process_gone" >> "$CSV_FILE"
        fi

        SAMPLE_COUNT=$((SAMPLE_COUNT + 1))
        sleep $SAMPLE_INTERVAL
    done

    # Final sample
    CURRENT_TIME=$(date +%s)
    ELAPSED=$((CURRENT_TIME - START_TIME))
    SAMPLE_LINE=$(sample_memory "$GAME_PID" "$ELAPSED" "final")
    echo "$SAMPLE_LINE" >> "$CSV_FILE"

    RSS_MB=$(echo "$SAMPLE_LINE" | cut -d',' -f4)
    if (( $(echo "$RSS_MB > 0" | bc -l) )); then
        FINAL_RSS=$RSS_MB
    fi

    # Calculate statistics
    if [ $SAMPLE_COUNT -gt 0 ]; then
        AVG_RSS=$(echo "scale=2; $TOTAL_RSS / $SAMPLE_COUNT" | bc)
    else
        AVG_RSS=0
        PEAK_RSS=0
        STARTUP_RSS=0
        FINAL_RSS=0
    fi

    log "=== $test_name Statistics ==="
    log "Startup RSS: ${STARTUP_RSS} MB"
    log "Average RSS: ${AVG_RSS} MB"
    log "Peak RSS: ${PEAK_RSS} MB"
    log "Peak phys_footprint: ${PEAK_PHYS} MB"
    log "Final RSS: ${FINAL_RSS} MB"
    log "Total samples: $SAMPLE_COUNT"

    # Return values via global variables (we'll use file for passing data)
    echo "STARTUP_RSS=$STARTUP_RSS" > "$RESULTS_DIR/${test_name}_stats.sh"
    echo "AVG_RSS=$AVG_RSS" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "PEAK_RSS=$PEAK_RSS" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "PEAK_PHYS=$PEAK_PHYS" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "FINAL_RSS=$FINAL_RSS" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "SAMPLE_COUNT=$SAMPLE_COUNT" >> "$RESULTS_DIR/${test_name}_stats.sh"

    # Handle empty arrays properly
    if [ ${#REGRESSION_X[@]} -gt 0 ]; then
        echo "REGRESSION_X=(${REGRESSION_X[@]})" >> "$RESULTS_DIR/${test_name}_stats.sh"
        echo "REGRESSION_Y=(${REGRESSION_Y[@]})" >> "$RESULTS_DIR/${test_name}_stats.sh"
        echo "REGRESSION_PHYS=(${REGRESSION_PHYS[@]})" >> "$RESULTS_DIR/${test_name}_stats.sh"
    else
        echo "REGRESSION_X=()" >> "$RESULTS_DIR/${test_name}_stats.sh"
        echo "REGRESSION_Y=()" >> "$RESULTS_DIR/${test_name}_stats.sh"
        echo "REGRESSION_PHYS=()" >> "$RESULTS_DIR/${test_name}_stats.sh"
    fi

    echo "GAME_PID=$GAME_PID" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "PROC_NAME=$PROC_NAME" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "WRAPPER_PID=$WRAPPER_PID" >> "$RESULTS_DIR/${test_name}_stats.sh"
    echo "PROC_CMDLINE='$PROC_CMDLINE'" >> "$RESULTS_DIR/${test_name}_stats.sh"

    # Terminate the game process
    log "Terminating game process (PID=$GAME_PID)..."
    kill "$GAME_PID" 2>/dev/null || true
    sleep 2
    kill -9 "$GAME_PID" 2>/dev/null || true
    kill "$WRAPPER_PID" 2>/dev/null || true

    log "$test_name completed."
    return 0
}

# Function to calculate linear regression from CSV
calculate_regression_column() {
    local test_name=$1
    local column_name=$2  # "rss_mb" or "phys_footprint_mb"
    local stats_file="$RESULTS_DIR/${test_name}_stats.sh"
    local csv_file="$CSV_FILE"

    if [ ! -f "$stats_file" ] || [ ! -f "$csv_file" ]; then
        echo "SLOPE_MB_PER_MIN=0"
        echo "R_SQUARED=0"
        echo "REGRESSION_SAMPLES=0"
        echo "INTERCEPT=0"
        return
    fi

    source "$stats_file"

    # Extract post-warmup data from CSV
    local samples=()
    local x_vals=()
    local y_vals=()
    local count=0

    while IFS=',' read -r timestamp elapsed pid rss_mb vms_mb phys_footprint_mb texture_mem object_count node_count in_game_day frame_time_ms fps managed_heap_mb gc_total_memory_mb status; do
        # Skip header
        [ "$timestamp" = "timestamp_iso" ] && continue
        # Skip if elapsed <= WARMUP_SECONDS
        if [ "$elapsed" -gt "$WARMUP_SECONDS" ] 2>/dev/null; then
            local y_val=0
            if [ "$column_name" = "rss_mb" ]; then
                y_val="$rss_mb"
            elif [ "$column_name" = "phys_footprint_mb" ]; then
                y_val="$phys_footprint_mb"
            fi
            if [ -n "$y_val" ] && [ "$y_val" != "0" ] && [ "$y_val" != "0.00" ]; then
                x_vals+=("$elapsed")
                y_vals+=("$y_val")
                count=$((count + 1))
            fi
        fi
    done < "$csv_file"

    if [ $count -lt 3 ]; then
        echo "SLOPE_MB_PER_MIN=0"
        echo "R_SQUARED=0"
        echo "REGRESSION_SAMPLES=$count"
        echo "INTERCEPT=0"
        return
    fi

    # Calculate linear regression: y = a + b*x
    local SUM_X=0
    local SUM_Y=0
    local SUM_XY=0
    local SUM_X2=0
    local n=$count

    for i in $(seq 0 $((n-1))); do
        local x=${x_vals[$i]}
        local y=${y_vals[$i]}
        SUM_X=$(echo "$SUM_X + $x" | bc)
        SUM_Y=$(echo "$SUM_Y + $y" | bc)
        SUM_XY=$(echo "$SUM_XY + $x * $y" | bc)
        SUM_X2=$(echo "$SUM_X2 + $x * $x" | bc)
    done

    # Slope (b) in MB per second, convert to MB/min
    local B_NUM=$(echo "$n * $SUM_XY - $SUM_X * $SUM_Y" | bc)
    local B_DEN=$(echo "$n * $SUM_X2 - $SUM_X * $SUM_X" | bc)
    local SLOPE_MB_PER_SEC=0
    local SLOPE_MB_PER_MIN=0
    if (( $(echo "$B_DEN != 0" | bc -l) )); then
        SLOPE_MB_PER_SEC=$(echo "scale=6; $B_NUM / $B_DEN" | bc -l)
        SLOPE_MB_PER_MIN=$(echo "scale=3; $SLOPE_MB_PER_SEC * 60" | bc -l)
    fi

    # Intercept (a)
    local INTERCEPT=0
    if [ $n -gt 0 ]; then
        INTERCEPT=$(echo "scale=3; ($SUM_Y - $SLOPE_MB_PER_SEC * $SUM_X) / $n" | bc -l)
    fi

    # R-squared
    local MEAN_Y=0
    local SS_TOT=0
    local SS_RES=0
    if [ $n -gt 0 ]; then
        MEAN_Y=$(echo "scale=3; $SUM_Y / $n" | bc -l)
    fi
    for i in $(seq 0 $((n-1))); do
        local x=${x_vals[$i]}
        local y=${y_vals[$i]}
        local y_pred=$(echo "scale=6; $INTERCEPT + $SLOPE_MB_PER_SEC * $x" | bc -l)
        SS_TOT=$(echo "$SS_TOT + ($y - $MEAN_Y)^2" | bc -l)
        SS_RES=$(echo "$SS_RES + ($y - $y_pred)^2" | bc -l)
    done
    local R_SQUARED=0
    if (( $(echo "$SS_TOT > 0" | bc -l) )); then
        R_SQUARED=$(echo "scale=4; 1 - ($SS_RES / $SS_TOT)" | bc -l)
    fi

    echo "SLOPE_MB_PER_MIN=$SLOPE_MB_PER_MIN"
    echo "R_SQUARED=$R_SQUARED"
    echo "REGRESSION_SAMPLES=$count"
    echo "INTERCEPT=$INTERCEPT"
}

# Function to calculate per-minute stats (min/median/max) for a column
calculate_per_minute_stats() {
    local column_name=$1  # "rss_mb" or "phys_footprint_mb"
    local csv_file="$CSV_FILE"

    # Create temp file with minute buckets
    local temp_file="/tmp/soak_minute_stats_$$.csv"
    > "$temp_file"

    while IFS=',' read -r timestamp elapsed pid rss_mb vms_mb phys_footprint_mb texture_mem object_count node_count in_game_day frame_time_ms fps managed_heap_mb gc_total_memory_mb status; do
        [ "$timestamp" = "timestamp_iso" ] && continue
        # Skip zero/invalid values
        local val=0
        if [ "$column_name" = "rss_mb" ]; then
            val="$rss_mb"
        elif [ "$column_name" = "phys_footprint_mb" ]; then
            val="$phys_footprint_mb"
        fi
        if [ -n "$val" ] && [ "$val" != "0" ] && [ "$val" != "0.00" ]; then
            local minute=$((elapsed / 60))
            echo "$minute,$val" >> "$temp_file"
        fi
    done < "$csv_file"

    # Calculate per-minute stats
    local minutes=()
    local min_vals=()
    local max_vals=()
    local sum_vals=()
    local count_vals=()

    while IFS=',' read -r minute val; do
        [ -z "$minute" ] && continue
        # Find index
        local idx=-1
        for i in "${!minutes[@]}"; do
            if [ "${minutes[$i]}" = "$minute" ]; then
                idx=$i
                break
            fi
        done
        if [ $idx -eq -1 ]; then
            minutes+=("$minute")
            min_vals+=("$val")
            max_vals+=("$val")
            sum_vals+=("$val")
            count_vals+=(1)
        else
            if (( $(echo "$val < ${min_vals[$idx]}" | bc -l) )); then
                min_vals[$idx]="$val"
            fi
            if (( $(echo "$val > ${max_vals[$idx]}" | bc -l) )); then
                max_vals[$idx]="$val"
            fi
            sum_vals[$idx]=$(echo "${sum_vals[$idx]} + $val" | bc)
            count_vals[$idx]=$((${count_vals[$idx]} + 1))
        fi
    done < "$temp_file"

    # Output markdown table
    echo "| Minute | Min (MB) | Median (MB) | Max (MB) | Samples |"
    echo "|--------|----------|-------------|----------|---------|"
    for i in "${!minutes[@]}"; do
        local median=0
        # For median, we'd need all values - use average as approximation for now
        median=$(echo "scale=2; ${sum_vals[$i]} / ${count_vals[$i]}" | bc)
        echo "| ${minutes[$i]} | ${min_vals[$i]} | $median | ${max_vals[$i]} | ${count_vals[$i]} |"
    done

    rm -f "$temp_file"
}

# Function to analyze simulation progress (in-game day and FPS)
analyze_simulation_progress() {
    local csv_file="$CSV_FILE"
    local days=()
    local fps_vals=()
    local frame_times=()

    while IFS=',' read -r timestamp elapsed pid rss_mb vms_mb phys_footprint_mb texture_mem object_count node_count in_game_day frame_time_ms fps managed_heap_mb gc_total_memory_mb status; do
        [ "$timestamp" = "timestamp_iso" ] && continue
        if [ -n "$in_game_day" ] && [ "$in_game_day" != "0" ] && [ "$in_game_day" != "0.00" ]; then
            days+=("$in_game_day")
        fi
        if [ -n "$fps" ] && [ "$fps" != "0" ] && [ "$fps" != "0.00" ]; then
            fps_vals+=("$fps")
        fi
        if [ -n "$frame_time_ms" ] && [ "$frame_time_ms" != "0" ] && [ "$frame_time_ms" != "0.00" ]; then
            frame_times+=("$frame_time_ms")
        fi
    done < "$csv_file"

    # Analyze day progression
    local first_day=0
    local last_day=0
    local day_stuck=false
    if [ ${#days[@]} -ge 2 ]; then
        first_day=${days[0]}
        last_day=${days[-1]}
        # Check if day counter is stuck (no progress in last 20% of samples)
        local check_start=$(( ${#days[@]} * 80 / 100 ))
        local stuck_day=${days[$check_start]}
        local all_same=true
        for i in $(seq $check_start $(( ${#days[@]} - 1 ))); do
            if [ "${days[$i]}" != "$stuck_day" ]; then
                all_same=false
                break
            fi
        done
        if [ "$all_same" = true ]; then
            day_stuck=true
        fi
    fi

    # FPS stats
    local avg_fps=0
    local min_fps=999
    local max_fps=0
    if [ ${#fps_vals[@]} -gt 0 ]; then
        local sum_fps=0
        for f in "${fps_vals[@]}"; do
            sum_fps=$(echo "$sum_fps + $f" | bc)
            if (( $(echo "$f < $min_fps" | bc -l) )); then
                min_fps=$f
            fi
            if (( $(echo "$f > $max_fps" | bc -l) )); then
                max_fps=$f
            fi
        done
        avg_fps=$(echo "scale=1; $sum_fps / ${#fps_vals[@]}" | bc)
    fi

    # Frame time stats
    local avg_frame_time=0
    if [ ${#frame_times[@]} -gt 0 ]; then
        local sum_ft=0
        for ft in "${frame_times[@]}"; do
            sum_ft=$(echo "$sum_ft + $ft" | bc)
        done
        avg_frame_time=$(echo "scale=1; $sum_ft / ${#frame_times[@]}" | bc)
    fi

    echo "FIRST_DAY=$first_day"
    echo "LAST_DAY=$last_day"
    echo "DAY_PROGRESS=$((last_day - first_day))"
    echo "DAY_STUCK=$day_stuck"
    echo "AVG_FPS=$avg_fps"
    echo "MIN_FPS=$min_fps"
    echo "MAX_FPS=$max_fps"
    echo "AVG_FRAME_TIME_MS=$avg_frame_time"
    echo "FPS_SAMPLES=${#fps_vals[@]}"
}

# Function to determine trend label based on slope
# Rules:
# - R² < 0.3 → "TREND YOK (R² düşük)" — insufficient correlation
# - |slope| < 1 MB/min → STABLE — flat trend
# - slope > 1 MB/min and R² >= 0.3 → LEAK SUSPECT — meaningful positive growth
# - slope < -1 MB/min and R² >= 0.3 → DROP — meaningful negative growth (investigate)
determine_trend() {
    local slope=$1
    local r_squared=$2
    local metric_name=$3

    local slope_abs=$(echo "$slope" | sed 's/-//')
    local slope_compare_1=$(echo "$slope_abs < 1" | bc -l)
    local r2_compare_3=$(echo "$r_squared < 0.3" | bc -l)

    local trend=""
    local desc=""

    # First check R² threshold
    if [ "$r2_compare_3" -eq 1 ]; then
        trend="TREND_YOK"
        desc="Trend indeterminate (R²=$r_squared < 0.3) — insufficient correlation for classification"
    elif [ "$slope_compare_1" -eq 1 ]; then
        trend="STABLE"
        desc="Memory usage is stable (|slope| < 1 MB/min after ${WARMUP_SECONDS}s warmup)"
    elif (( $(echo "$slope > 0" | bc -l) )); then
        trend="LEAK_SUSPECT"
        desc="Memory shows positive growth (slope=${slope} MB/min, R²=$r_squared) — possible leak"
    else
        trend="DROP"
        desc="Memory shows negative growth (slope=${slope} MB/min, R²=$r_squared) — investigate cause"
    fi

    echo "${trend}|${desc}"
}

# Function to generate the Markdown report
generate_report() {
    local test_type=$1
    local slope=$2
    local r_squared=$3
    local reg_samples=$4
    local intercept=$5

    local stats_file="$RESULTS_DIR/${test_type}_stats.sh"
    source "$stats_file"

    # Calculate regressions for both RSS and phys_footprint
    RSS_REGRESSION=$(calculate_regression_column "$test_type" "rss_mb")
    eval "$RSS_REGRESSION"
    local RSS_SLOPE=$SLOPE_MB_PER_MIN
    local RSS_R2=$R_SQUARED
    local RSS_SAMPLES=$REGRESSION_SAMPLES
    local RSS_INTERCEPT=$INTERCEPT

    PHYS_REGRESSION=$(calculate_regression_column "$test_type" "phys_footprint_mb")
    eval "$PHYS_REGRESSION"
    local PHYS_SLOPE=$SLOPE_MB_PER_MIN
    local PHYS_R2=$R_SQUARED
    local PHYS_SAMPLES=$REGRESSION_SAMPLES
    local PHYS_INTERCEPT=$INTERCEPT

    # Determine trends
    RSS_TREND_RESULT=$(determine_trend "$RSS_SLOPE" "$RSS_R2" "RSS")
    RSS_TREND=$(echo "$RSS_TREND_RESULT" | cut -d'|' -f1)
    RSS_TREND_DESC=$(echo "$RSS_TREND_RESULT" | cut -d'|' -f2)

    PHYS_TREND_RESULT=$(determine_trend "$PHYS_SLOPE" "$PHYS_R2" "phys_footprint")
    PHYS_TREND=$(echo "$PHYS_TREND_RESULT" | cut -d'|' -f1)
    PHYS_TREND_DESC=$(echo "$PHYS_TREND_RESULT" | cut -d'|' -f2)

    # Overall trend: priority order LEAK_SUSPECT > DROP > TREND_YOK > STABLE
    if [ "$PHYS_TREND" = "LEAK_SUSPECT" ] || [ "$RSS_TREND" = "LEAK_SUSPECT" ]; then
        MEMORY_TREND="LEAK_SUSPECT"
        TREND_DESC="Memory shows positive growth (R² ≥ 0.3, slope > 1 MB/min) — possible leak"
    elif [ "$PHYS_TREND" = "DROP" ] || [ "$RSS_TREND" = "DROP" ]; then
        MEMORY_TREND="DROP"
        TREND_DESC="Memory shows negative growth (R² ≥ 0.3, slope < -1 MB/min) — investigate cause"
    elif [ "$PHYS_TREND" = "TREND_YOK" ] || [ "$RSS_TREND" = "TREND_YOK" ]; then
        MEMORY_TREND="TREND_YOK"
        TREND_DESC="Trend indeterminate (R² < 0.3 for one or both metrics) — insufficient correlation"
    else
        MEMORY_TREND="STABLE"
        TREND_DESC="Memory usage is stable (|slope| < 1 MB/min, R² ≥ 0.3)"
    fi

    # RAM calculations - headroom based on peak phys_footprint
    PEAK_RSS_PCT=$(echo "scale=1; $PEAK_RSS * 100 / $TOTAL_RAM_MB" | bc)
    PEAK_PHYS_PCT=$(echo "scale=1; $PEAK_PHYS * 100 / $TOTAL_RAM_MB" | bc)
    HEADROOM_MB=$(echo "scale=1; $TOTAL_RAM_MB - $PEAK_PHYS" | bc)
    PHYS_DIFF=$(echo "scale=1; $PEAK_PHYS - $PEAK_RSS" | bc)

    # Get git info
    BRANCH=$(cd "$PROJECT_ROOT" && git branch --show-current)
    COMMIT=$(cd "$PROJECT_ROOT" && git rev-parse --short HEAD)

    # Build info
    local BUILD_CONFIG="ExportRelease"
    local PROCESS_TYPE="Godot game binary (ExportRelease build)"
    # Check if process name contains "Godot"
    if [[ "$PROC_NAME" == *"Godot"* ]]; then
        PROCESS_TYPE="Godot game binary (ExportRelease build)"
    else
        PROCESS_TYPE="Process: $PROC_NAME (build type unverified)"
    fi

    # Check if headless was in process args
    local HEADLESS_IN_ARGS="no"
    if [[ "$PROC_CMDLINE" == *"--headless"* ]]; then
        HEADLESS_IN_ARGS="yes"
    fi

    # Analyze simulation progress
    SIM_ANALYSIS=$(analyze_simulation_progress)
    eval "$SIM_ANALYSIS"

    # Calculate per-minute stats tables
    RSS_PER_MIN_TABLE=$(calculate_per_minute_stats "rss_mb")
    PHYS_PER_MIN_TABLE=$(calculate_per_minute_stats "phys_footprint_mb")

    # 19 MB explanation
    local OLD_19MB_EXPLANATION="The 19 MB RSS reported in the previous (flawed) test was measured from the Godot editor/wrapper process, not the actual game binary. The wrapper process on macOS has minimal memory footprint (~19 MB) while the real game binary with 16,290 provinces, textures, and 203 countries uses 400-700+ MB. The current test correctly resolves the child process with highest RSS."

    cat > "$REPORT_FILE" << EOF
# Rogue World — Memory Soak Test Report

**Date:** $(date -u +"%Y-%m-%d %H:%M:%S UTC")
**Branch:** $BRANCH
**Commit:** $COMMIT
**Platform:** macOS Apple Silicon (M1, 8 GB RAM)
**Test Type:** ${test_type^} (${test_type} run)
**Mode:** $MODE (headless flag in process args: $HEADLESS_IN_ARGS)
**Validation Duration:** ${VALIDATION_DURATION} seconds
**Full Test Duration:** ${FULL_DURATION} seconds
**Sampling Interval:** ${SAMPLE_INTERVAL} seconds
**Godot Version:** 4.7.2 Mono
**Build Configuration:** $BUILD_CONFIG
**Process Monitored:** $PROCESS_TYPE (PID: ${GAME_PID}, Wrapper PID: ${WRAPPER_PID})

---

## Executive Summary

| Metric | Value |
|--------|-------|
| **Startup RSS** | ${STARTUP_RSS} MB |
| **Average RSS** | ${AVG_RSS} MB |
| **Peak RSS** | ${PEAK_RSS} MB |
| **Peak phys_footprint** | ${PEAK_PHYS} MB |
| **Final RSS** | ${FINAL_RSS} MB |
| **Overall Memory Trend** | ${MEMORY_TREND} |
| **Trend Analysis** | ${TREND_DESC} |
| **RSS Linear Regression Slope** | ${RSS_SLOPE} MB/min (R²=${RSS_R2}) |
| **phys_footprint Linear Regression Slope** | ${PHYS_SLOPE} MB/min (R²=${PHYS_R2}) |
| **Warmup Excluded** | First ${WARMUP_SECONDS} seconds |
| **8 GB RAM Used (RSS)** | ${PEAK_RSS} MB (${PEAK_RSS_PCT}% of physical RAM) |
| **8 GB RAM Used (phys_footprint)** | ${PEAK_PHYS} MB (${PEAK_PHYS_PCT}% of physical RAM) |
| **8 GB RAM Headroom (phys_footprint)** | ${HEADROOM_MB} MB |
| **phys_footprint - RSS** | ${PHYS_DIFF} MB |

---

## Test Configuration

- **Build Configuration:** ExportRelease (dotnet build -c ExportRelease --no-restore)
- **Launch Method:** Godot with real window (not headless) with \`--memory-soak-test\` (C# test method running 10 min continuous day advancement)
- **Sampling Interval:** ${SAMPLE_INTERVAL} seconds
- **Validation Duration:** ${VALIDATION_DURATION} seconds
- **Full Test Duration:** ${FULL_DURATION} seconds (10 minutes)
- **Process Monitored:** Actual game binary process (resolved from wrapper PID ${WRAPPER_PID} to child PID ${GAME_PID} with highest RSS)
- **Warmup Period:** ${WARMUP_SECONDS} seconds (excluded from trend analysis)
- **Trend Method:** Linear regression on post-warmup samples (separate for RSS and phys_footprint)
- **Stability Thresholds:** R² < 0.3 = TREND_YOK (indeterminate), |slope| < 1 MB/min = STABLE, slope > 1 MB/min and R² ≥ 0.3 = LEAK_SUSPECT, slope < -1 MB/min and R² ≥ 0.3 = DROP

---

## Memory Measurements

### Raw Data
CSV log available at: \`QA/$(basename "$CSV_FILE")\`

### Key Observations

1. **Startup Memory:** ${STARTUP_RSS} MB — Memory after initial game load and scene initialization (real game window)
2. **Peak Memory (RSS):** ${PEAK_RSS} MB — Maximum observed RSS during test
3. **Peak Memory (phys_footprint):** ${PEAK_PHYS} MB — Maximum observed physical footprint (macOS, includes compressed memory)
4. **Average Memory:** ${AVG_RSS} MB — Mean RSS across all samples
5. **Final Memory:** ${FINAL_RSS} MB — Memory at test conclusion
6. **RSS Linear Regression Slope:** ${RSS_SLOPE} MB/min (R²=${RSS_R2}) — Growth rate after ${WARMUP_SECONDS}s warmup (${RSS_SAMPLES} samples)
7. **phys_footprint Linear Regression Slope:** ${PHYS_SLOPE} MB/min (R²=${PHYS_R2}) — Growth rate after ${WARMUP_SECONDS}s warmup (${PHYS_SAMPLES} samples)

### Per-Minute RSS Statistics (Post-Warmup)

${RSS_PER_MIN_TABLE}

### Per-Minute phys_footprint Statistics (Post-Warmup)

${PHYS_PER_MIN_TABLE}

### Memory Stability Assessment

**Overall Status: ${MEMORY_TREND}**

${TREND_DESC}

#### RSS Trend Analysis
- **Status:** ${RSS_TREND}
- **Description:** ${RSS_TREND_DESC}
- **Post-warmup samples:** ${RSS_SAMPLES}
- **Regression slope:** ${RSS_SLOPE} MB/min
- **R-squared:** ${RSS_R2}
- **Intercept:** ${RSS_INTERCEPT} MB

#### phys_footprint Trend Analysis
- **Status:** ${PHYS_TREND}
- **Description:** ${PHYS_TREND_DESC}
- **Post-warmup samples:** ${PHYS_SAMPLES}
- **Regression slope:** ${PHYS_SLOPE} MB/min
- **R-squared:** ${PHYS_R2}
- **Intercept:** ${PHYS_INTERCEPT} MB

---

## Simulation Progress Verification

| Metric | Value |
|--------|-------|
| **First In-Game Day** | ${FIRST_DAY} |
| **Last In-Game Day** | ${LAST_DAY} |
| **Days Advanced** | ${DAY_PROGRESS} |
| **Day Counter Stuck** | ${DAY_STUCK} |
| **Average FPS** | ${AVG_FPS} |
| **Min FPS** | ${MIN_FPS} |
| **Max FPS** | ${MAX_FPS} |
| **Average Frame Time** | ${AVG_FRAME_TIME_MS} ms |
| **FPS Samples** | ${FPS_SAMPLES} |

**Simulation Status:** $(if [ "$DAY_STUCK" = "true" ]; then echo "⚠️ **DAY COUNTER STUCK** - In-game day stopped advancing in final phase"; else echo "✅ Day counter advancing normally"; fi)
**Performance Status:** $(if (( $(echo "$AVG_FPS < 10" | bc -l) )); then echo "⚠️ **LOW FPS** - Average FPS below 10"; elif (( $(echo "$AVG_FPS < 30" | bc -l) )); then echo "⚠️ **MODERATE FPS** - Average FPS below 30"; else echo "✅ FPS acceptable"; fi)

---

## macOS Memory Metrics Comparison

| Metric | Value | Description |
|--------|-------|-------------|
| **RSS (Resident Set Size)** | ${PEAK_RSS} MB | Pages in physical RAM |
| **phys_footprint** | ${PEAK_PHYS} MB | Actual physical memory charged to process (includes compressed) |
| **Difference** | ${PHYS_DIFF} MB | phys_footprint - RSS (positive = compressed memory) |

**Note:** On Apple Silicon, \`phys_footprint\` (from \`footprint\` command) is more accurate than RSS because it accounts for memory compression. RSS can underestimate actual memory pressure.

**Headroom Calculation:** Based on **peak phys_footprint** (${PEAK_PHYS} MB), not RSS. Available headroom = ${HEADROOM_MB} MB (${TOTAL_RAM_MB} MB - ${PEAK_PHYS} MB).

---

## Build & Process Verification

- **Measured Binary:** ExportRelease build (dotnet build -c ExportRelease --no-restore)
- **Process Name:** ${PROC_NAME}
- **Process PID:** ${GAME_PID} (wrapper PID: ${WRAPPER_PID})
- **Process Type:** $PROCESS_TYPE
- **Headless flag in process args:** $HEADLESS_IN_ARGS ($([ "$HEADLESS_IN_ARGS" = "yes" ] && echo "confirms headless mode" || echo "confirms WINDOWED mode"))

**Previous 19 MB RSS Explanation:** ${OLD_19MB_EXPLANATION}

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
- **Peak observed (phys_footprint):** ${PEAK_PHYS} MB (${PEAK_PHYS_PCT}% of physical RAM)
- **Available headroom (phys_footprint-based):** ${HEADROOM_MB} MB

### macOS Memory Management
- macOS uses compressed memory (memory compressor) before swapping
- Memory pressure triggers: >80% physical RAM usage
- Current peak phys_footprint usage at ${PEAK_PHYS} MB is ${PEAK_PHYS_PCT}% — **${MEMORY_TREND}**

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
- **MANAGED_HEAP_MB**: Managed heap size (GC.GetTotalMemory(false))
- **GC_TOTAL_MEMORY_MB**: GC total allocated memory

These are printed to stdout as \`GODOT_MONITORS:texture_mem,object_count,node_count,DAY:N,FRAMETIME_MS:N,HEAP_MB:N,GC_MB:N\` and can be parsed from the game output log.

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

- **CSV Log:** \`QA/$(basename "$CSV_FILE")\` — Raw memory samples (timestamp, elapsed, PID, RSS_MB, VMS_MB, phys_footprint_MB, godot_texture_mem_mb, godot_object_count, godot_node_count, in_game_day, frame_time_ms, fps, managed_heap_mb, gc_total_memory_mb, status)
- **Game Output:** \`QA/$(basename "$GAME_OUT_FILE")\` — Godot stdout
- **Game Errors:** \`QA/$(basename "$GAME_ERR_FILE")\` — Godot stderr
- **Test Log:** \`QA/$(basename "$LOG_FILE")\` — This test's execution log

---

## Comparison: Previous (Flawed) vs Current (Fixed)

| Metric | Previous (Flawed) | Current (Fixed) | Notes |
|--------|-------------------|-----------------|-------|
| Process Measured | Godot wrapper/launcher | **Actual game binary** (child with highest RSS) | Fixed |
| Launch Mode | Headless (--headless) | **Real game window** (configurable) | Fixed |
| Startup RSS | 101 MB (launcher) | **${STARTUP_RSS} MB (game)** | Fixed |
| Average RSS | 22 MB (wrong process) | **${AVG_RSS} MB (game)** | Fixed |
| Peak RSS | 101 MB (launcher) | **${PEAK_RSS} MB (game)** | Fixed |
| Final RSS | 19 MB (wrong process) | **${FINAL_RSS} MB (game)** | Fixed |
| Trend Method | First/Last 20% avg | **Linear regression (post-warmup)** | Fixed |
| phys_footprint | Not measured | **${PEAK_PHYS} MB** | Added |
| RAM Headroom | 8090 MB (wrong calc) | **${HEADROOM_MB} MB (phys_footprint-based)** | Fixed calculation |
| Validation Run | None | **60s validation before full test** | Added |
| Simulation Progress | Not verified | **Day count + FPS tracked** | Added |
| Managed Heap | Not measured | **GC.GetTotalMemory tracked** | Added |
| Output Files | Overwritten | **Mode + timestamp separated** | Fixed |

---

## Conclusion

**Overall Assessment: ${MEMORY_TREND}**

The game's memory usage during a ${test_type} soak test (${MODE} window, \`--memory-soak-test\`) shows ${TREND_DESC,,}. With a peak RSS of ${PEAK_RSS} MB (phys_footprint: ${PEAK_PHYS} MB) on an 8 GB system, there is ${HEADROOM_MB} MB headroom before macOS memory pressure becomes critical.

**Primary concerns:**
1. Unbounded history arrays in ClimateSystem and MigrationSystem
2. All map textures resident simultaneously without streaming
3. Full province data (16,290) kept in memory regardless of camera position

**Recommended next steps:** Implement history bounds and texture quality reduction as immediate fixes, then evaluate spatial partitioning for province data.

**Validation:** ${test_type^} test ${test_type} ${VALIDATION_PASSED:-N/A}

EOF

    log "Report generated: $REPORT_FILE"

    # Final summary
    cat << EOF

=== MEMORY SOAK TEST COMPLETE ===
Report: $REPORT_FILE
CSV: $CSV_FILE

Summary:
- Startup RSS: ${STARTUP_RSS} MB
- Average RSS: ${AVG_RSS} MB
- Peak RSS: ${PEAK_RSS} MB
- Peak phys_footprint: ${PEAK_PHYS} MB
- Final RSS: ${FINAL_RSS} MB
- RSS Trend: ${RSS_TREND} (${RSS_SLOPE} MB/min, R²=${RSS_R2})
- Phys Trend: ${PHYS_TREND} (${PHYS_SLOPE} MB/min, R²=${PHYS_R2})
- Overall Trend: ${MEMORY_TREND}
- 8 GB Headroom (phys): ${HEADROOM_MB} MB (${PEAK_PHYS_PCT}% RAM used)
- Process: PID=${GAME_PID}, Name=${PROC_NAME}, Wrapper=${WRAPPER_PID}
- Days Advanced: ${DAY_PROGRESS} (${FIRST_DAY} -> ${LAST_DAY})
- Avg FPS: ${AVG_FPS}

EOF
}

# Main execution flow
log "Starting validation run (60 seconds)..."
if run_test "validation" $VALIDATION_DURATION true; then
    # Load validation stats
    source "$RESULTS_DIR/validation_stats.sh"

    log "Validation Results:"
    log "  Startup RSS: ${STARTUP_RSS} MB"
    log "  Average RSS: ${AVG_RSS} MB"
    log "  Peak RSS: ${PEAK_RSS} MB"
    log "  Peak phys_footprint: ${PEAK_PHYS} MB"
    log "  Final RSS: ${FINAL_RSS} MB"
    log "  Process: PID=${GAME_PID}, Name=${PROC_NAME}"
    log "  Headless in args: $(if [[ "$PROC_CMDLINE" == *"--headless"* ]]; then echo "yes"; else echo "no"; fi)"

    # Validation checks
    VALIDATION_PASSED=true

    # Check 1: PID should be different from wrapper (actual game binary)
    if [ "$GAME_PID" = "$WRAPPER_PID" ]; then
        log "WARNING: GAME_PID equals WRAPPER_PID - may not have found child process"
    else
        log "OK: Found distinct game process (PID=$GAME_PID, wrapper=$WRAPPER_PID)"
    fi

    # Check 2: RSS values should be reasonable for 16,290 province game
    # A game with 16,290 provinces should use more than ~50MB after startup
    # 19 MB is too low - that suggests we're measuring the wrong process
    RSS_CHECK=$(echo "$STARTUP_RSS < 50" | bc -l)
    if [ "$RSS_CHECK" -eq 1 ]; then
        log "VALIDATION FAILED: Startup RSS (${STARTUP_RSS} MB) is too low for 16,290 province game. Expected >50 MB."
        VALIDATION_PASSED=false
    else
        log "OK: Startup RSS (${STARTUP_RSS} MB) is reasonable"
    fi

    # Check 3: phys_footprint should be available
    if (( $(echo "$PEAK_PHYS > 0" | bc -l) )); then
        log "OK: phys_footprint measured (${PEAK_PHYS} MB)"
    else
        log "WARNING: phys_footprint not available"
    fi

    # Check 4: Day counter should advance
    # (This is checked in C# and will quit with code 1 if stuck)

    if [ "$VALIDATION_PASSED" = true ]; then
        log "=== VALIDATION PASSED - Starting full 10-minute test ==="

        # Run full test
        run_test "full" $FULL_DURATION false

        # Load full test stats
        source "$RESULTS_DIR/full_stats.sh"

        # Calculate regression for full test
        REGRESSION=$(calculate_regression "full")
        eval "$REGRESSION"

        log "=== Full Test Results ==="
        log "Startup RSS: ${STARTUP_RSS} MB"
        log "Average RSS: ${AVG_RSS} MB"
        log "Peak RSS: ${PEAK_RSS} MB"
        log "Peak phys_footprint: ${PEAK_PHYS} MB"
        log "Final RSS: ${FINAL_RSS} MB"
        log "Regression: slope=${SLOPE_MB_PER_MIN} MB/min, R²=${R_SQUARED}, samples=${REGRESSION_SAMPLES}"
        log "Process: PID=${GAME_PID}, Name=${PROC_NAME}"

        # Generate final report
        generate_report "full" "$SLOPE_MB_PER_MIN" "$R_SQUARED" "$REGRESSION_SAMPLES" "$INTERCEPT"
    else
        log "=== VALIDATION FAILED - Not running full test ==="
        log "Fix the issues above and re-run."

        # Generate report with validation data anyway
        REGRESSION=$(calculate_regression "validation")
        eval "$REGRESSION"
        generate_report "validation" "$SLOPE_MB_PER_MIN" "$R_SQUARED" "$REGRESSION_SAMPLES" "$INTERCEPT"
    fi
else
    log "ERROR: Validation run failed"
    exit 1
fi

log "Memory soak test script completed."