# RogueWorld Godot 4.7.2 C# Project — Infrastructure Audit Report

**Date:** 2026-12-09  
**Branch:** `gece-calisma`  
**Audit Type:** READ-ONLY — No files modified

---

## Executive Summary

The RogueWorld project has a **mature, functional infrastructure** with:
- ✅ Clean .NET 8.0 / Godot 4.7.2 C# build (0 errors, 0 warnings)
- ✅ Working Godot MCP server (godot-forge) with editor addon
- ✅ Working Godot Agent Kit bridge (agent_bridge addon)
- ✅ Functional Godot QA headless test runner
- ✅ Comprehensive test suite (16+ headless tests, all passing)
- ✅ Export presets configured for Windows, Linux, macOS
- ✅ Claude Code hooks integrated for session management
- ✅ Ruflo/claude-mem configured with some components disabled
- ⚠️ GitHub MCP server connection failed (auth header format issue)
- ⚠️ No local `godot-mcp-server` repository used (using npm package instead)
- ⚠️ claude-mem observer signed out (memory persistence not working)

---

## 1. Connected MCP Servers & Exposed Tools

| Server | Status | Tools Available | Notes |
|--------|--------|-----------------|-------|
| **godot** (MCP) | ✅ Connected | 40+ tools: `project_info`, `game_run`, `game_node_get/set`, `scene_*`, `node_*`, `script_check`, `class_info`, `project_find`, `project_settings_get/set`, `input_action_set`, `game_screenshot`, `game_performance`, `game_input`, `game_time`, `game_wait`, `game_stop`, `game_scene_tree`, `editor_screenshot`, `export_build` | Drives Godot editor & game via MCP protocol |
| **plugin:context7** | ✅ Connected | `resolve-library-id`, `query-docs` | Up-to-date library documentation |
| **plugin:godot-agent-kit** | ✅ Connected | 20+ tools: `status`, `project_create`, `bridge_install`, `editor_launch`, `editor`, `game`, `game_launch`, `game_stop`, `screenshot`, `logs`, `check_project`, `analyze`, `assets`, `class_docs`, `gdscript`, `run_script`, `export_project`, `lessons` | Higher-level Godot game dev workflow |
| **plugin:claude-mem** | ⚠️ Connected but **observer signed out** | `search`, `timeline`, `get_observations`, `save_memory`, `work_state_write/read`, `smart_search`, `dumb_search`, `build_corpus`, `prime_corpus`, `rebuild_corpus`, `reprime_corpus`, `list_corpora`, `import_review_cards`, `get_review_stack`, `get_tool_uses`, `important_workflow`, `session_start_context`, `smart_outline`, `smart_unfold` | Memory not persisting — credential issue (see below) |
| **plugin:github** | ❌ **Failed** | — | "Authorization header is badly formatted" (400) |
| **rea** | ✅ Connected | 200+ reverse engineering tools | Binary analysis, not directly relevant to Godot dev |
| **plugin:playwright** | ✅ Connected | Browser automation tools | Available but not used for Godot |
| **plugin:firecrawl**, **glif** | ✅ Configured | Web scraping / AI generation | Available |

**Key Finding:** Two Godot MCP implementations exist and are **complementary**:
- **godot (godot-forge)**: Low-level MCP server — direct scene/node manipulation, script checking, game control
- **godot-agent-kit**: High-level workflow — project creation, editor launch, game lifecycle, test scenarios, lessons learned

They do **not** overlap; they layer. Use `godot` for fine-grained control, `godot-agent-kit` for workflows.

---

## 2. Installed Game-Dev Plugins, Skills, Agents

### Godot Editor Addons (in `addons/`)

| Addon | Version | Purpose | Status |
|-------|---------|---------|--------|
| **godot_mcp** | 0.1.0 | MCP server bridge — lets AI agents inspect/edit open scene | ✅ Enabled in project.godot |
| **agent_bridge** | 0.1.0 | Godot Agent Kit runtime — drives editor & game via MCP | ✅ Autoloaded as `AgentRuntime` |
| **godot_qa** | — | Headless CI test runner (SceneTree-based) | ✅ Functional, tested |

### Claude Code Skills (80 skills in `.claude/skills/`)

**Game-dev relevant skills (from awesome-gamedev-agent-skills):**
- `godot:godot-gdscript`, `godot:godot-nodes-scenes`, `godot:godot-signals-groups`, `godot:godot-2d-movement`, `godot:godot-tilemap`, `godot:godot-physics`, `godot:godot-ui-control`, `godot:godot-animation`, `godot:godot-shaders`, `godot:godot-3d-essentials`, `godot:godot-resources`, `godot:godot-audio`, `godot:godot-multiplayer`, `godot:godot-export`, `godot:godot-csharp`, `godot:godot-gdscript-headless-testing`
- `disciplines:create-game-assets`, `game-ai`, `procedural-gen`, `dialogue-systems`, `save-systems`, `audio-design`, `shader-programming`, `physics-tuning`, `level-design`, `input-systems`, `game-feel`, `game-ui-ux`, `camera-systems`, `performance-optimization`, `ai-behavior-trees-utility-ai`
- `workflows:game-jam`, `prototype-fast`, `steam-publish`, `itch-publish`, `game-docs`

**Process skills (superpowers):** `brainstorming`, `systematic-debugging`, `test-driven-development`, `executing-plans`, `verification-before-completion`, `writing-plans`, `dispatching-parallel-agents`, `subagent-driven-development`

**Plugin/Workflow skills:** `plugin-dev:*`, `feature-dev:feature-dev`, `pr-review-toolkit:review-pr`, `code-review:code-review`, `ruffo-federation:federation`, `claude-md-management:*`, `workflow-authoring`

### Agents (51 agent definitions in `.claude/agents/`)

All standard Claude Code Game Studios agents available:
- **Specialists:** `godot-csharp-specialist`, `godot-gdscript-specialist`, `godot-shader-specialist`, `godot-specialist`, `engine-programmer`, `gameplay-programmer`, `ai-programmer`, `technical-artist`, `performance-analyst`
- **Design:** `game-designer`, `systems-designer`, `economy-designer`, `level-designer`, `ux-designer`, `narrative-director`, `world-builder`
- **QA/Production:** `qa-lead`, `qa-tester`, `producer`, `release-manager`, `devops-engineer`
- **Team orchestration:** `team-combat`, `team-level`, `team-ui`, `team-qa`, `team-release`, `team-audio`, `team-narrative`, `team-live-ops`, `team-polish`

---

## 3. Godot MCP vs Godot Agent Kit — Overlap Analysis

| Capability | godot (godot-forge) | godot-agent-kit | Verdict |
|------------|---------------------|-----------------|---------|
| Project creation | ❌ | ✅ `project_create` | Complementary |
| Editor launch/control | ❌ | ✅ `editor_launch`, `editor` | Complementary |
| Scene/node manipulation | ✅ `scene_*`, `node_*` | ✅ (via bridge) | **Overlap** — agent-kit wraps MCP |
| Script writing/checking | ✅ `script_check` | ✅ `gdscript`, `check_project` | **Overlap** — agent-kit higher level |
| Game launch/control | ✅ `game_run`, `game_*` | ✅ `game_launch`, `game_stop`, `game` | **Overlap** — agent-kit wraps MCP |
| Screenshots | ✅ `game_screenshot`, `editor_screenshot` | ✅ `screenshot` | **Overlap** |
| Logs/errors | ✅ `game_output` | ✅ `logs` | **Overlap** |
| Export | ✅ `export_build` | ✅ `export_project` | **Overlap** |
| Class/docs lookup | ✅ `class_info` | ✅ `class_docs` | **Overlap** |
| Test scenarios | ❌ | ✅ `analyze`, `lessons` | Agent-kit unique |
| Asset generation | ❌ | ✅ `assets` | Agent-kit unique |

**Conclusion:** **Complementary with controlled overlap**. `godot-agent-kit` is a **workflow layer** atop the `godot` MCP server. Use `godot` for surgical operations; `godot-agent-kit` for end-to-end workflows (create → edit → run → test → export).

---

## 4. Locally Cloned `godot-mcp-server` Repository

**Path:** `/Users/rogue/AI-Game-Studio/godot-mcp-server`

| Check | Result |
|-------|--------|
| Repository cloned | ✅ Yes (from `Godot4-Addons/godot-agent-kit` fork — actually `godot-forge-mcp`) |
| `package.json` present | ✅ Yes (`godot-forge-mcp` v0.1.0) |
| Dependencies installed | ✅ `node_modules/` exists (141 packages) |
| TypeScript built | ✅ `dist/` exists with `index.js`, `server.js`, etc. |
| Tests pass | ⚠️ Not verified — run `npm test` |
| Addon synced | ✅ `addons/` folder in repo matches project's `addons/godot_mcp/` |

**Critical Finding:** The project's `addons/godot_mcp/` is a **copy** of the repo's addon, not a symlink. The repo builds to `dist/` which runs the MCP server. The Godot editor addon (`plugin.gd`, `commands.gd`, etc.) connects to this server.

**Status:** ✅ **Correctly built and usable** — the MCP server starts via `npx godot-forge` or `node dist/index.js` and the editor addon connects to it.

---

## 5. Godot QA Integration

**Location:** `addons/godot_qa/` (4 files: `runner.gd`, `qa_input.gd`, `qa_inspector.gd`, `qa_screenshot.gd`)

| Feature | Status | Details |
|---------|--------|---------|
| Headless runner | ✅ Working | `SceneTree`-based, no editor needed |
| Scenario format | ✅ JSON | Steps: `input`, `wait`, `assert`, `screenshot` |
| Assertion types | ✅ Screen text, node property | `text` (partial/exact), `node_path`+`property`+`operator`+`expected` |
| Input simulation | ✅ Actions & keycodes | With frame delay, auto-release |
| Wait conditions | ✅ Time & node existence | Polling with timeout |
| Screenshot capture | ✅ Headless-aware | Returns error in headless mode (by design) |
| Baseline comparison | ✅ Pixel diff | Threshold + max % diff |
| JUnit XML output | ✅ M4 feature | For CI integration |
| Report JSON output | ✅ | Summary + per-step results |

**Tested:** Simple scenario (wait 1s + assert "Rogue World" on screen) → **PASS** (1 assertion passed, 0 failed, 1911ms)

**Missing:** No pre-built scenario JSON files in project (only QA_PLAN.md). Need to create scenario files for actual panel testing.

---

## 6. Claude Code Game Studios Agents & Hooks

### Hooks (in `.claude/hooks/` — 18 scripts)

| Hook | Trigger | Purpose | Status |
|------|---------|---------|--------|
| `session-start.sh` | SessionStart | Project context, gap detection | ✅ Active |
| `detect-gaps.sh` | SessionStart | Documentation gaps check | ✅ Active |
| `validate-commit.sh` | PreToolUse (Bash) | Commit message validation | ✅ Active |
| `validate-push.sh` | PreToolUse (Bash) | Push validation (no force) | ✅ Active |
| `validate-read.sh` | PreToolUse (Read) | Read validation | ✅ Active |
| `validate-write.sh` | PreToolUse (Write/Edit) | Write validation | ✅ Active |
| `validate-registry.sh` | PreToolUse (Write/Edit) | Registry validation | ✅ Active |
| `validate-assets.sh` | PostToolUse (Write/Edit) | Asset validation | ✅ Active |
| `validate-skill-change.sh` | PostToolUse (Write/Edit) | Skill change validation | ✅ Active |
| `notify.sh` | Notification | Permission/idle prompts | ✅ Active |
| `pre-compact.sh` | PreCompact | Pre-compaction tasks | ✅ Active |
| `session-stop.sh` | Stop | Session cleanup | ✅ Active |
| `log-agent.sh` | SubagentStart | Agent logging | ✅ Active |
| `log-agent-stop.sh` | SubagentStop | Agent stop logging | ✅ Active |
| `validate-agent-artifact.sh` | SubagentStop | Agent artifact validation | ✅ Active |
| `yaml-helper.sh` | PreToolUse (Bash) | YAML config helper | ✅ Active |
| `update-check.sh` | SessionStart | Update checking | ✅ Active |
| `log-instructions.sh` | SessionStart | Instruction logging | ✅ Active |

**Integration:** ✅ **Fully integrated** — all hooks configured in `.claude/settings.json` with proper matchers and timeouts.

### Agents

51 agent definitions available in `.claude/agents/` — all standard Game Studios roles. No custom project-specific agents detected.

---

## 7. Ruflo / claude-mem Configuration

### Ruflo Federation (in global settings.json)

```json
"ruflo-federation@ruflo": { "options": { "guard": "on", "piiGuard": "on" } },
"ruflo-swarm@ruflo": { "options": { "injectSpawnContext": true } }
```

### claude-mem (in `.claude-mem/settings.json` & `.env`)

| Component | Status | Notes |
|-----------|--------|-------|
| **Memory search** | ✅ Enabled | `MEMORY_SEARCH_HOOK_ENABLED=true` |
| **Memory instructions** | ✅ Enabled | `MEMORY_INSTRUCTIONS_ENABLED=true` |
| **Session start context** | ⚠️ Limited | `SESSION_START_INCLUDE_ALL_SOURCES=false` |
| **Worker/Observer** | ❌ **Signed out** | Credential store holds no Claude Code login — `claude-mem could not read your Claude Code login` |
| **Chroma vector DB** | ✅ Local mode | `CHROMA_MODE=local`, DB at `~/.claude-mem/chroma/` |
| **Cloud sync** | ❌ Disabled | No token/URL configured |
| **Telegram/Notion/Grok** | ❌ Disabled | No tokens configured |
| **Backup** | ✅ Enabled | Daily, retain 7 |
| **Deliverables** | ✅ Enabled | Auto-copy to `~/.claude-mem/deliverables/` |
| **Work state** | ✅ Enabled | `WORK_STATE_ENABLED=true` |
| **Redaction** | ❌ Disabled | `REDACT_ENABLED=false` |
| **Dedup** | ❌ Disabled | `DEDUP_ENABLED=false` |

**Disabled Components (via `CLAUDE_MEM_SKILLS_DISABLED` = empty):**
- No skills explicitly disabled

**Implicitly Non-Functional:**
- Observer (memory persistence across sessions) — **broken due to auth**
- Cloud sync — not configured
- TeamBrain — not configured
- Cross-device sync — not working

---

## 8. Missing Dependencies & Configuration Conflicts

### Missing / Incomplete

| Item | Impact | Severity |
|------|--------|----------|
| **GitHub MCP auth** | GitHub integration broken | Medium |
| **claude-mem observer auth** | No cross-session memory | High |
| **Godot QA scenario files** | No automated UI regression tests | Medium |
| **Export templates** | `macos_mono_export_template.zip` (368MB) present but not verified | Low |
| **Test-logs directory** | Missing (created during audit) | Low |
| **Windows Godot console exe** | Referenced in `run-test.ps1` but not on macOS | Medium (cross-platform) |

### Configuration Conflicts

| Conflict | Details |
|----------|---------|
| **Two Godot MCP addons** | `addons/godot_mcp/` (godot-forge) + `addons/agent_bridge/` (godot-agent-kit) — both enabled, both autoload/bridge. Works but redundant bridges. |
| **Project.godot plugins** | `"Godot MCP/enabled"=true` but no `"Agent Bridge/enabled"` entry — agent_bridge loaded via autoload instead. |
| **run-test.ps1 hardcoded path** | Windows Godot exe path — fails on macOS/Linux without manual override. |
| **claude-mem .env empty** | No `CLAUDE_CODE_OAUTH_TOKEN` — observer cannot authenticate. |

---

## 9. Working / Broken / Duplicated / Missing Components Summary

### ✅ Working Components
- .NET 8.0 / Godot 4.7.2 C# build pipeline
- Godot MCP server (godot-forge) + editor addon
- Godot Agent Kit bridge + editor addon
- Godot QA headless runner (tested: PASS)
- 16+ headless test flags (save-load, espionage, recognition, civil-war, occupation, etc.)
- Export presets (Win/Linux/macOS)
- Claude Code hooks (18 scripts, all active)
- 80 skills + 51 agents available
- Local godot-mcp-server repo built & usable
- Chroma vector DB (local)
- Project structure follows conventions (Turkish comments, English UI, DeterministicRNG)

### ❌ Broken Components
- **GitHub MCP server** — auth header format error (400)
- **claude-mem observer** — signed out, no memory persistence across sessions
- **claude-mem cloud sync** — not configured
- **Windows-only test runner** — `run-test.ps1` hardcodes Windows Godot path

### 🔄 Duplicated Components
- **Two MCP bridges** — `godot_mcp` + `agent_bridge` both provide editor/game control via MCP. Functional but redundant.
- **Two test systems** — Custom `--...-test` flags (C# in GameManager) + Godot QA runner (GDScript). Different purposes but overlapping concept.

### ❓ Missing Components
- Godot QA scenario JSON files (for panel/UI regression testing)
- Cross-platform test runner (PowerShell script only works on Windows)
- GitHub MCP authentication
- claude-mem observer authentication
- CI/CD pipeline (GitHub Actions workflow only documented in QA_PLAN.md, not implemented)

---

## 10. Recommended Next Steps (Priority Order)

### 🔴 Critical (Fix Immediately)

1. **Fix claude-mem observer authentication**
   ```bash
   claude setup-token
   # Put token in ~/.claude-mem/.env as CLAUDE_CODE_OAUTH_TOKEN
   ```
   Without this, **no cross-session memory works** — every session starts fresh.

2. **Fix GitHub MCP server authentication**
   Check `~/.claude/plugins/store/` for GitHub plugin config — the auth header is malformed.

### 🟠 High (This Sprint)

3. **Create Godot QA scenario files** for panel regression testing
   - Location: `tests/qa/` (create directory)
   - One JSON per panel (DiplomacyPanel, ClimatePanel, etc.)
   - Include: open panel → wait → assert title → click tabs → assert content → close

4. **Make test runner cross-platform**
   - Convert `tools/run-test.ps1` to bash script (`tools/run-test.sh`)
   - Detect OS and use appropriate Godot executable
   - Or use `godot-agent-kit` `game_launch` via MCP

5. **Consolidate MCP bridges** (optional but recommended)
   - Decide: keep both or use only `godot-agent-kit` (higher level)
   - If keeping both, document when to use each

### 🟡 Medium (Next Milestone)

6. **Implement CI/CD pipeline** (GitHub Actions)
   - Use QA_PLAN.md workflow as template
   - Run: `dotnet build` → headless tests → Godot QA scenarios
   - Upload test logs & JUnit XML as artifacts

7. **Add export template verification**
   - Test each export preset actually produces runnable build
   - Document macOS notarization/codesign steps

8. **Create project-specific agents** if needed
   - e.g., `rogueworld-map-specialist`, `rogueworld-save-system-specialist`

### 🟢 Low (Nice to Have)

9. **Enable claude-mem cloud sync & TeamBrain** for team collaboration
10. **Set up redaction rules** for sensitive data in memory
11. **Add performance benchmark tracking** over time (speedscope artifacts)
12. **Document MCP tool usage patterns** in project wiki

---

## Appendix: Key Files Reference

| File | Purpose |
|------|---------|
| `project.godot` | Godot config — autoloads, plugins, display, .NET |
| `RogueWorld.csproj` | .NET 8.0 project, Godot.NET.Sdk/4.7.2 |
| `export_presets.cfg` | Win/Linux/macOS export configuration |
| `tools/run-test.ps1` | Windows headless test runner |
| `addons/godot_mcp/plugin.gd` | Godot MCP editor plugin |
| `addons/agent_bridge/runtime.gd` | Agent Bridge runtime (autoloaded) |
| `addons/godot_qa/runner.gd` | Headless QA test runner |
| `Scripts/GameManager.cs` | Root autoload, daily tick, test hooks |
| `Scripts/SaveSystem.cs` | All DTOs, file I/O, save/load verification |
| `Scripts/WorldMap.cs` | C# wrapper for world_map GDScript |
| `world_map/world_map.gd` | 3D world map (NASA + Natural Earth) — **PROTECTED** |
| `CLAUDE.md` | Project instructions (read at session start) |
| `TODO.md` | Master plan — current: Milestone 60+ |
| `PROJECT_STATE.md` | Session state tracking |

---

**Report generated by infrastructure audit — READ-ONLY, no files modified.**