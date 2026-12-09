# RogueWorld v1.0 — Release Notes

## Build Information
- **Platform**: macOS (universal binary, ARM64 + x86_64)
- **Godot Version**: 4.7.2.stable.mono
- **.NET**: 8.0
- **Export Date**: 2026-12-09
- **Build Type**: Release (headless export via `--export-release "macOS"`)
- **Git Tag**: `v1.0` (commit d9e3e91)

## What's Included
- Grand strategy gameplay with 203 countries (modern_world scenario, 2026-10-15 start)
- Full diplomacy, economy, military, research, and politics systems
- International organizations (UN, NATO, EU, etc.) with membership mechanics
- Civil war and foreign intervention systems
- Country recognition mechanics for newborn states
- Save/Load system with deterministic A==B verification
- Procedural flag generation for countries without custom assets
- Leader system with 50 fictional leaders
- Constitution, law, parliament, and judiciary systems
- Victory conditions (Economic, Military, Territorial, Global Leader, Survival)
- Election & political career depth (promises, debates, coalitions, opposition)
- Realistic trade, strategic commodity exchange & macroeconomics
- Multi-issue leader bargaining & international summits
- Character life, donors & succession system
- War's impact on domestic politics & mediation
- Climate, environment & energy transition
- Migration & refugee crises
- Espionage missions with effects (intelligence, tech theft, sabotage, propaganda)
- Occupation system with province-level control
- Formable nations & releasable countries
- Advisor system (Economy/Security/Media)

## Known Limitations
1. **Unsigned Application**: First launch requires "Open Anyway" in macOS Security & Privacy settings (right-click → Open, or System Settings → Privacy & Security → Allow).
2. **Export Crash on macOS (CLI Launch Only)**: When launched from **Terminal/CLI** (`./Rogue World` or `dotnet run`), the exported app crashes during runtime with `mutex lock failed: Invalid argument` (SIGABRT) ~3-5s after main menu loads. **When launched properly via `open` (Finder/double-click), the app is STABLE at main menu for 5+ minutes with no crash** (verified 2026-12-09 automated test: 300s runtime, 0 crashes, 0 new .ips). The CLI launch crash is not representative of user experience. Note: SIGTERM on quit generates a crash report (.ips); this is expected on forced close, not a runtime stability issue.
3. **Windows/Linux Export**: Not tested in this release. Export presets exist but have not been validated. v1.0 is macOS-only.
4. **Audio Assets**: Placeholder/procedural audio only. Custom audio assets not yet integrated.
5. **Flags**: 50/203 countries have custom PNG flags; remaining 153 use procedural generation.

## Verification
- ✅ `dotnet build` — 0 errors, 29 warnings (expected DTO field warnings)
- ✅ All 16 headless tests PASS:
  - `--save-load-test --scenario=modern_world` (A==B)
  - `--balance-test`
  - `--war-politics-test`
  - `--character-legacy-test`
  - `--donor-test`
  - `--politics-depth-test`
  - `--trade-test`
  - `--negotiation-test`
  - `--climate-test`
  - `--migration-test`
  - `--advisor-test`
  - `--decisions-test`
  - `--espionage-mission-test`
  - `--recognition-test`
  - `--occupation-test`
  - `--soak-test --soak-years=1`
- ✅ Main menu persistence fix verified: Bootstrap adds MainMenu as child (freed on scene change)
- ✅ .pck contains map data binaries (albedo.bin, height.bin, ids.bin, borders.bin)
- ✅ DLL timestamp confirms fresh build

## Installation
1. Download `RogueWorld-v1.0-macOS.zip`
2. Unzip to desired location
3. Right-click `Rogue World.app` → Open → "Open Anyway" (first launch only)
4. Game launches to main menu; click START GAME → select scenario → play

## NASIL AÇILIR (macOS)
Uygulama **imzasız ve notarize edilmemiştir**. macOS uyarı verirse:
- **Yöntem 1 (GUI)**: `Rogue World.app` üzerinde **Sağ tık → Aç** → açılan diyalogta **Aç** butonuna tıkla.
- **Yöntem 2 (Terminal)**: `xattr -cr RogueWorld.app` komutunu uygulama klasöründe çalıştır, sonra çift tıkla aç.

Her iki yöntem de "kaynak doğrulanamıyor" uyarısını atlatır. Bu işlem sadece **ilk açılışta** gerekir.

## Release Package
- **File**: `RogueWorld-v1.0-macOS.zip` (216 MB)
- **Location**: `~/Desktop/RogueBuild/RogueWorld-v1.0-macOS.zip`
- **Created**: `ditto -c -k --keepParent RogueWorld.app RogueWorld-v1.0-macOS.zip`

## Credits & Licenses
See `CREDITS.md` for third-party asset attributions and licenses. No HoI4 copyrighted assets used. Map data from Natural Earth (public domain).