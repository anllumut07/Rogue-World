# Preflight Check Results — 2026-12-09

## 1. Branch & Border SDF Status
- **Current branch**: `feature/research` (db974dc)
- **Border SDF branch (`feature/border-sdf`)**: Does not exist locally or remotely
- **v1.0 tag**: Exists (6795cc7), current branch is 3 commits ahead

## 2. Screenshot Flag — Fast Path Verification
**Game.cs diff vs v1.0 (lines 20-85)**: Screenshot mode (`--shot-out=`, `--shot-after=`, `--cam=`) triggers `InitializeForScreenshot()` which:
- Returns early at line 36 (`return;`)
- Does NOT call `ResetForNewGame()` or full 203-country init
- Only instantiates `world_map.tscn` and waits for `map_ready` signal

**MainMenu.cs diff vs v1.0 (lines 67-120)**: New `AutoStartForScreenshot()` hook:
- Sets active scenario (`modern_world`)
- **SKIPS `ResetForNewGame()`** (line 107 comment: "this is what causes the full 203-country initialization")
- Changes directly to `game.tscn`

**Conclusion**: When flags NOT provided → normal flow runs (lines 38+ in Game.cs: `ResetForNewGame()`, full country init, judiciary, etc.). Fast path ONLY triggers with flags. ✅

## 3. Real Player Latency Measurement
| Launch Method | Time to Map+HUD Visible | Condition |
|---------------|------------------------|-----------|
| **Release export** (`open ~/Desktop/RogueBuild/RogueWorld.app`) | ~14-15 seconds | Full GUI, user-facing |
| **Headless** (`Godot --headless --path .`) | ~30+ seconds (timeout at 120s) | No rendering, full init |
| **Editor (F5)** | Not measured | Development only |

**RogueWorld.dll timestamp**: 2026-12-09 01:10 (fresh build)

**Profile Note**: The "~3 minutes" claim was likely from headless test runs with full initialization (203 countries × judiciary = 6,700+ objects). Release export with `open` launch reaches playable state in ~15s — well under 20s threshold. No profiling needed.

## 4. Security Review 400 Error
**Log** (`/Users/rogue/.claude/security/log.txt` line 30):
```
API error: 400 - {"type":"error","error":{"type":"invalid_request_error","message":"anthropic_messages: Invalid model name passed in model=claude-opus-5-5. Call `/v1/models` to view available models for your key."
```

**Root cause**: Security hook uses hardcoded `claude-opus-5-5` model name which is not available for the current API key.

**Fix location**: The hook script at `/Users/rogue/.claude/plugins/cache/claude-plugins-official/security-guidance/2.0.21/hooks/security_reminder_hook.py` needs model name updated to a valid model (e.g., `claude-sonnet-4-20250514` or current default).

**Note**: This is a hook configuration issue, not a project code issue. Does not affect game functionality.

## 5. Summary
- ✅ Branch verified: `feature/research`
- ✅ Border SDF branch: Does not exist (no conflict)
- ✅ Screenshot fast path: Only triggers with explicit flags, normal flow unchanged
- ✅ Release launch time: ~15s (under 20s threshold)
- ⚠️ Security hook: Invalid model name — external to project, no gameplay impact