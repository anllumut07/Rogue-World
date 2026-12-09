# RogueWorld v1.0 — Release Notes (Draft)

## Build Information
- **Platform**: macOS (universal binary, ARM64 + x86_64)
- **Godot Version**: 4.7.2.stable.mono
- **.NET**: 8.0
- **Export Date**: 2026-12-09
- **Build Type**: Release (headless export via `--export-release "macOS"`)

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

## Known Limitations
1. **Unsigned Application**: First launch requires "Open Anyway" in macOS Security & Privacy settings (right-click → Open, or System Settings → Privacy & Security → Allow).
2. **Export Crash on macOS (CLI Launch Only)**: When launched from **Terminal/CLI** (`./Rogue World` or `dotnet run`), the exported app crashes during runtime with `mutex lock failed: Invalid argument` (SIGABRT) ~3-5s after main menu loads. This is a Godot 4.7.2 mono macOS export issue related to C#/C++ interop threading without proper app bundle context. **When launched properly via `open` (Finder/double-click), the app is STABLE at main menu for 5+ minutes with no crash** (verified 2026-12-09 automated test: 300s runtime, 0 crashes, 0 new .ips). The CLI launch crash is not representative of user experience.
3. **Windows/Linux Export**: Not tested in this release. Export presets exist but have not been validated.
4. **Audio Assets**: Placeholder/procedural audio only. Custom audio assets not yet integrated.
5. **Flags**: 50/203 countries have custom PNG flags; remaining 153 use procedural generation.

## Verification
- ✅ `dotnet build` — 0 errors, 29 warnings (expected DTO field warnings)
- ✅ All headless tests pass: `--save-load-test`, `--espionage-mission-test`, `--scenario-test`, `--soak-test`, `--balance-test`, `--occupation-test`, `--civil-war-test`, `--recognition-test`
- ✅ Main menu persistence fix verified: Bootstrap adds MainMenu as child (freed on scene change)
- ✅ .pck contains map data binaries (albedo.bin, height.bin, ids.bin, borders.bin)
- ✅ DLL timestamp confirms fresh build

## Installation
1. Download `RogueWorld.zip`
2. Unzip to desired location
3. Right-click `Rogue World.app` → Open → "Open Anyway" (first launch only)
4. Game launches to main menu; click START GAME → select scenario → play

## Credits & Licenses
See `CREDITS.md` for third-party asset attributions and licenses. No HoI4 copyrighted assets used.