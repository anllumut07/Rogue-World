# HANDOFF — Main Menu Persistence Fix

## Issue
Exported macOS app: pressing START GAME opens ScenarioSelectPanel → game.tscn, but MainMenu stays on top of HUD/map.

## Root Cause
Bootstrap.cs loaded MainMenu as direct child of root Viewport (`GetTree().Root.AddChild(main_menu)`). When `ChangeSceneToFile("res://Scenes/game.tscn")` is called, Godot only frees the current scene root (Bootstrap node), NOT arbitrary children of the root Viewport. MainMenu persisted because it wasn't a child of Bootstrap.

## Fix Applied
**File:** `Scripts/Bootstrap.cs` (lines 35-36)
```csharp
// Before:
var main_menu = main_menu_scene.Instantiate();
GetTree().Root.AddChild(main_menu);

// After:
var main_menu = main_menu_scene.Instantiate();
AddChild(main_menu); // Child of Bootstrap → freed on scene change
```
Also removed `QueueFree()` so Bootstrap stays alive as scene root until replaced.

## Verification
- ✅ `dotnet build` — 0 errors, 29 warnings (expected DTO fields)
- ✅ Export: `macOS` → `~/Desktop/RogueBuild/RogueWorld.app`
- ✅ `.pck` contains `.bin` map data (albedo.bin, height.bin, ids.bin, borders.bin)
- ✅ DLL timestamp: 8 Ara 16:41 (fresh build)

## Next Steps
- Manual GUI test: launch exported app, click START GAME, verify MainMenu disappears and HUD/map visible
- If issue persists, check ScenarioSelectPanel.OnStartPressed → ClosePanel() + ChangeSceneToFile flow

## Git
- `ui/MainUI.tscn` reverted (removed unwanted .svg icon change)
- `Scripts/Bootstrap.cs` fixed
- Commit and push to `gece-calisma`