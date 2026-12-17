# Rogue World — CLAUDE.md (Project Instructions)

## Build / Run / Test Commands

| Task | Command |
|------|---------|
| **Build** | `dotnet build` (must be 0 errors / 0 warnings) |
| **Headless Import** | `./Godot_mono.app/Contents/MacOS/Godot --headless --path . --import` (macOS proje kökü) |
| **Run Test** | `./Godot_mono.app/Contents/MacOS/Godot --headless --path . -- --<test-name>` (macOS — `--path . --` ZORUNLU!) veya Windows'ta `powershell -File tools\run-test.ps1 --<test-name>` |
| **Key Tests** | `--save-load-test --scenario=modern_world` (A==B determinism; `historical_1936` kaldırıldı), `--espionage-mission-test`, `--scenario-test`, `--soak-test`, `--balance-test`, `--occupation-test`, `--civil-war-test`, `--recognition-test` |
| **Run All Tests** | Run each `--...-test` flag sequentially; all must exit code 0 |
| **Editor Play** | Open Godot editor → F5 (manual visual/interaction test) |

**Godot executable (macOS):** `./Godot_mono.app/Contents/MacOS/Godot`  
**Godot executable (Windows fallback):** `C:\Users\rogue\Desktop\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`  
**Do NOT say "Godot not installed / headless failed" — it works.**

## Code Conventions

- **Comments:** Turkish
- **UI Text:** English
- **Debug Logs:** `GD.Print` with `[SystemName]` prefix
- **RNG:** ONLY `DeterministicRNG` (xorshift64*). `new Random()` FORBIDDEN
- **Save/Load:** Every new system implements `GetSaveData()` / `LoadSaveData()` + DTO in `SaveSystem.cs` + registration in `GameManager.ResetForNewGame()` + summary hash in `SaveLoadTest.BuildSummaryCore()`
- **File Encoding:** BOM-less UTF-8 (all .cs, .json, .yaml)
- **JSON Loading:** Always use `IncludeFields = true` in `JsonSerializerOptions`
- **Log Load Counts:** Every system logs record count on startup (`GD.Print($"[System] X records loaded")`)
- **Mouse/Input:** Never break: right-drag pan, wheel zoom, WASD, country click. Panels ≤ 1152×648, `MouseFilter.Stop` backdrop when open, release on close.
- **Test Code:** `--<name>-test` hooks only; never run in normal gameplay.

## Git Rules

- Commit after each meaningful module/fix: `git commit -m "feat: descriptive message" && git push origin gece-calisma`
- **NEVER `git push --force`** — stop and ask user if needed
- No keys, `.env`, `config.yaml` secrets, or large binaries in commits
- Commit messages in English, descriptive

## PUSH RULE (Mandatory)

After EVERY completed milestone or stage, when build is 0 errors/0 warnings and all required tests pass:
- Update `PROJECT_STATE.md`
- `git add -A`
- Commit with a clear message
- `git push` to the current branch (`gece-calisma`)
- Never force-push, never push to main directly, never push if a test is failing
- If push fails, tell the user the error
- Also store the lesson in Ruflo memory (`--namespace patterns`)

## Session Start Protocol

**ALWAYS do this at the start of every session:**
1. Read `PROJECT_STATE.md` to understand current state
2. `git branch --show-current` → verify on `gece-calisma`
3. `git log --oneline -8` → recent history
4. `dotnet build` → verify clean build
5. Check `TODO.md` for the last completed milestone and continue from the next unchecked gameplay task one by one (currently starting at **Milestone 67**; `S6.5` export/audio/QA tasks wait until gameplay milestones and audio assets are ready)

## Session End Protocol

After every completed task:
1. Update `TODO.md` — mark `[x]` for completed sub-tasks
2. Update `PROGRESS.md` and `GECE-RAPOR.md` with what was done
3. `dotnet build` → must pass
4. Run relevant `--...-test` → must PASS
5. `git add -A && git commit -m "feat: ..." && git push origin gece-calisma`
6. Every 2 sub-tasks: update `GECE-RAPOR.md`

## Current Focus

**Completed: M52–M59 + Stage E Map Visual Fixes** (Map issue is solved and stable)
**Next Task:** Check `TODO.md` for the latest milestone status and implement unchecked gameplay milestones sequentially starting from **Milestone 60** (60 → 61 → 62 → 63 → 64). `S6.5` (Export/Audio/Final QA) remains deferred until gameplay milestones and sound assets are ready.

## Key Files to Know

| File | Purpose |
|------|---------|
| `Scripts/GameManager.cs` | Root autoload, daily tick, test hooks, save/load orchestration |
| `Scripts/SaveSystem.cs` | All DTOs, file I/O, `SaveLoadTest` A==B verification |
| `Scripts/RecognitionSystem.cs` | M48.3 recognition logic (newborn country recognition) |
| `Scripts/OrganizationSystem.cs` | M37 international organizations (membership, bonuses) |
| `Scripts/DiplomacySystem.cs` | Relations, diplomatic actions, AI evaluation |
| `Scripts/CasusBelliSystem.cs` | War justifications, tension |
| `Scripts/InterventionSystem.cs` | Foreign intervention in civil wars |
| `TODO.md` | Master plan — source of truth for what to do next |
| `PROJECT_STATE.md` | This file — read at session start |

## Autonomous Mode Rules (when active)

- No questions, no approval waits — pick most reasonable default, rationale to `GECE-RAPOR.md`
- Continue to next sub-task immediately after completion (only stop if: all TODO done/blocked, 5 API errors, `STOP.txt` exists)
- Standard prohibitions still apply: no main push, no force push, no key files, no project-external deletion, no `dotnet run`
- On API error/429: `powershell -Command "Start-Sleep 60"` then retry

# Harita Koruma Kuralları (KESİN)
- Harita görselleştirme ve shader sorunları çözülmüştür; çalışan harita sistemini BOZMA.
- Aşağıdaki dosya ve klasörlere HİÇBİR ŞEKİLDE dokunma, değiştirme, yeniden adlandırma veya silme:
  - `world_map/` (tüm `.gd` ve `.gdshader` dosyaları dahil)
  - `Shaders/`
  - `Scripts/WorldMap.cs`
  - Mevcut harita render, kamera, UV, katman sırası ve harita verisi yükleme kodları.
- Yeni bir oyun mekaniği harita verisi okuyacaksa yalnızca mevcut public API/sinyalleri kullan; harita kodunu değiştirme.
- HoI4'ün telifli dosyalarını kullanma; kullanılan her dış asset için `CREDITS.md`'ye kaynak ve lisans yaz.

## Process Safety Rules (M65.2a+)

- **godot-mcp ve godot-agent-kit** are Claude Code's MCP servers. **NEVER stop them with pkill/kill**.
- When starting tests, **record the PID**; during cleanup, **only stop PIDs you started yourself**. Do NOT use `pkill -f` patterns.
- List running Godot processes before starting tests (for reporting, not killing). Check if godot-mcp and godot-agent-kit are running; if not, only report — do NOT attempt to restart them.

## Lisans ve Kaynak Kuralları (M67+)

- **HOI4 dosyalarından isim/sayı/formül/ID/metin ALINMAZ** — sadece genel mekanik fikri alınır.
- Ticari oyun exe/binary decompile YASAK (REA/Ghidra/Hopper/IDA vb.).
- Yeni sistemler **yalnızca `docs/design/` altındaki ORIJİNAL belgelerine** dayanır.
- Eksik bilgi için kullanıcıya sorulur; tahminle doldurulmaz.
- Mevcut `Data/map/hoi4_style/` ve `Data/hoi4_imported/` — **yayın öncesi orijinal veriyle değiştirilecek** (plan: `docs/design/original_map_data.md`).
- `CREDITS.md` her dış asset için kaynak/lisans içermeli.