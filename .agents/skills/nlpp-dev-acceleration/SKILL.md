---
name: nlpp-dev-acceleration
description: >-
  Fast 3DS original-mechanics lookup, 1-second Roslyn C# compile check, APFS CoW
  worktree bootstrap, and context-budget SOP for nlpp-mobile. Activate whenever
  investigating original 3DS mechanics (code.bin, sleep_refine, condition_database,
  .sbin2), diagnosing/fixing gameplay bugs, working in git worktrees, or running
  C# compile and smoke tests.
---

# NLPP Fast Research, Compile & Context-Budget Workflow

Follow this workflow on every bug investigation, parity audit, and feature/fix branch to keep 3DS lookups under **1 second**, C# compile checks under **2 seconds**, and LLM per-step thinking latency low.

---

## 1. Context-Budget Discipline (Keep Thinking Time Fast)

LLM prefill and thinking latency grows super-linearly once a conversation exceeds ~80k–150k tokens. Prevent context bloat at the source:

1. **Never grep raw 30–70 MB export files** (`all-functions.c`, `decompiled.c`, `disassembly.tsv`, `xrefs.csv`) and **never write ad-hoc binary disassemblers** when `tools.LovePlusOriginalQuery` can answer in `< 0.1s`.
2. **Bound every CLI output** (`--max-lines 80`, `--limit 30`, `--grep <regex>`). Keep individual shell outputs under **120 lines**; if scanning large tables, filter and summarize inside a short Python script in `/tmp/`.
3. **Batch independent operations in one turn**: combine independent searches/reads in parallel tool calls rather than 20 sequential single-file turns.
4. **Right-size multi-agent delegation**:
   - **1–2 bugs**: handle directly (or use 1 read-only `research` subagent) to avoid multi-agent board coordination overhead.
   - **3+ independent subsystems**: fan out parallel subagents / workers, cap each worker to focused queries (`<= 20` tool calls), and require local `LovePlusFastCheck` before handoff.

---

## 2. Sub-Second 3DS Original Mechanics Lookup (`LovePlusOriginalQuery`)

Local developer checkouts already have all 23,223 `code.bin` functions pre-decompiled in `extracted/rea-code-bin/full/functions/`, Ghidra callgraph/xrefs/strings in `extracted/code-bin/exports/`, and ROM condition/script tables. Query them directly via the indexed SQLite cache (`Builds/tmp/original-index.sqlite`, auto-shared across worktrees):

```sh
# 1. Inspect index status (builds once in ~3s, opens in ~2ms thereafter)
python3 -m tools.LovePlusOriginalQuery status

# 2. Read a code.bin function's decompiled C + callers/callees + C# files citing it
python3 -m tools.LovePlusOriginalQuery func 0x4da218 --max-lines 80
python3 -m tools.LovePlusOriginalQuery func 0x40628c --grep "case 99|0x63"

# 3. Bidirectional C# <-> code.bin address map
python3 -m tools.LovePlusOriginalQuery csharp LoverPhotography
python3 -m tools.LovePlusOriginalQuery csharp 0x40bcd4

# 4. Instant incoming/outgoing xrefs, strings, and symbols (< 5ms)
python3 -m tools.LovePlusOriginalQuery xref 0x40628c --limit 30
python3 -m tools.LovePlusOriginalQuery string refine_condition
python3 -m tools.LovePlusOriginalQuery symbol Today

# 5. Query sleep_refine & condition_database paths (auto-resolves 64-bit SINF tokens to script+obj!)
python3 -m tools.LovePlusOriginalQuery condition                         # list all 13 sleep_refine roots
python3 -m tools.LovePlusOriginalQuery condition --root rtc_event_interrupt --limit 25
python3 -m tools.LovePlusOriginalQuery condition --selector 99 --limit 20
python3 -m tools.LovePlusOriginalQuery condition --token t118 --limit 20
python3 -m tools.LovePlusOriginalQuery condition --audit-selectors       # audit all 242 ROM selectors vs C#

# 6. Decode 64-bit route token <-> .sbin2 script & object index, or disassemble one object
python3 -m tools.LovePlusOriginalQuery token 0x140076057f000000
python3 -m tools.LovePlusOriginalQuery script t118 --obj 149 --max-lines 90
```

---

## 3. Fast C# Verification Tiers (1.8s -> 15s -> APK)

Do **not** launch full Unity Batchmode or APK builds just to check if C# edits compile:

1. **Tier 1 — Zero-Unity Roslyn Compile Check (`1.5s ~ 7s`, lock-free, works even in bare worktrees)**:
   ```sh
   # Compile git-modified .asmdef assemblies + downstream dependents (~1.5-2.5s)
   python3 -m tools.LovePlusFastCheck

   # Compile all 6 project runtime + editor assemblies (~7s)
   python3 -m tools.LovePlusFastCheck --all
   ```
   `LovePlusFastCheck` automatically borrows prebuilt reference DLLs from the primary Git worktree if the active worktree has no `Library/`.

2. **Tier 2 — Batched Unity EditMode Smoke Tests (`~12-25s` single Unity startup)**:
   ```sh
   mkdir -p Builds/tmp
   LOVEPLUS_EXTERNAL_CONTENT_ROOT="$PWD/resource/rom" \
   LOVEPLUS_SMOKE_METHODS="LovePlus.Demo.Editor.LovePlusDataManagementUiSmokeTest.RunFromCommandLine,LovePlus.Scenario.Editor.LoverHomeRtcSmokeTest.RunFromCommandLine" \
   /Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MacOS/Unity \
     -buildTarget Android -batchmode -nographics -quit -projectPath "$PWD" \
     -executeMethod LovePlus.Demo.Editor.LovePlusBatchSmokeRunner.RunFromCommandLine \
     -logFile Builds/tmp/batch-smoke.log
   git checkout -- ProjectSettings/ProjectSettings.asset
   ```

3. **Tier 3 — Isolated Worktree Self-Bootstrap (`~4s` APFS CoW, zero Bee bloat)**:
   - Creating a new worktree outside the repo:
     `python3 -m tools.LovePlusWorktree create ../nlpp-wt-fix -b fix/my-topic origin/develop`
   - Inside an already-created bare worktree (e.g. subagent `share` worktree) that needs local Unity smoke testing:
     `python3 -m tools.LovePlusWorktree prepare` (or `--skip-library` in `0.1s` if only running `LovePlusFastCheck` + Python tests).

4. **Tier 4 — Android APK Build**:
   - **Delivery / user acceptance (mandatory default per `AGENTS.md`)**: `LOVEPLUS_RELEASE_DEVELOPMENT=0` (`LOVEPLUS_APK_PROFILE=release`, `OptimizeSpeed` + Release C++), followed by `zipalign -f 4` and `apksigner sign` using the developer's external keystore outside the repository.
   - **Explicit local quick-iteration dev build only (when user explicitly asks for a fast dev APK)**: pass `LOVEPLUS_APK_PROFILE=fast` (`OptimizeSize` + Debug C++ config for faster Clang compilation).
