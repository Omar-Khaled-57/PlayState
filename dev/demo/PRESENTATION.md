# PlayState — Project Walkthrough for Discussion

> **Audience:** a college professor reviewing this project in a discussion.
> **Presenter:** me (the student who built it).
> **App version:** 0.2.0 (see `src/PlayState.App/PlayState.App.csproj`, `installer/PlayState.iss`).
>
> This document explains *what* PlayState is, *why* I built it this way, *how* it works end to end, and *what it honestly does not do*. Everything below is checked against the source in `src/`, the tests in `tests/`, and the docs in `docs/`. Where I claim something, I point at the file that proves it.

---

## 1. The one-paragraph pitch

**PlayState** is a local, offline **Windows desktop app** (WPF on .NET 10, C#) for **learning, designing, visualizing, and simulating finite-state machines (FSMs)**. You write a machine in a small readable DSL, see it rendered as an interactive graph, edit states and transitions either as text or by dragging on the canvas, and **simulate event flows** with a deterministic debugger (post events, step, run/pause, auto-cycle, jump, inspect an event log). Everything is stored **locally as JSON** under `%APPDATA%\PlayState\`. There is **no server, no cloud account, no network call, no database**. A single **local account** (scrypt-hashed password, optional profile picture, optional team name/role) gates access to *your own* workspace; it is **not** an authenticator for other apps. Built-in examples (Login, Sign-up, Admin sign-in, Password reset, Two-factor sign-in FSMs) make FSM concepts concrete. PlayState is my first WPF project.

It is **not** a code generator (yet), and it **does not execute** your guards or actions — it models state flow and logs what *would* happen.

---

## 2. What problem it solves / why it exists

Finite-state machines are a foundational CS concept (automata theory, compilers, UI state, protocols, model checking), but tools to *play* with them are often heavyweight, cloud-bound, or code-only. PlayState aims to be:

- **Self-contained:** install one Windows app; no account on a server; no setup of a backend; works offline.
- **Teaching-friendly:** a forgiving parser that returns *live* errors with line/column instead of crashing; a live graph; a transparent event log that records exactly why the machine moved (including "guard recorded but not evaluated", "event ignored", "following ε", entry/exit/transition actions *as recorded text*).
- **Source-of-truth simple:** the **DSL text is the single source of truth**; the graph is always derived from it. Graphical editing rewrites *only* the affected lines and **preserves your comments and formatting**. State colors/positions and saved event cycles are *view metadata*, stored separately, never baked into the grammar.
- **Deterministic:** same source + same event sequence ⇒ same state path. No randomness, no time-based behavior inside the machine.
- **Privacy-by-default:** no telemetry; nothing leaves the machine; secrets (passwords) are hashed, never stored in plaintext.
- **Honest about scope:** guards/actions are parsed and shown but **not executed**; no timers in the DSL; no hierarchical states; no code generation. I'd rather be precise than pretend.

**Inspiration:** the DSL is *inspired by* **Oxidate** (github.com/JoseClaudioSJr/Oxidate) — a readable FSM DSL. PlayState is **not a fork**, shares no code, and does **not** generate Rust. See `docs/product.md`.

---

## 3. Core concepts I need you to have in mind

- **FSM (finite-state machine):** a set of **states** + **transitions** between them. A transition has: `from`, `to`, optional **event**, optional **guard** `[condition]`, optional **action** `/ action_text`.
- **Initial state:** `[*] --> StateName`. Exactly one. Required.
- **Current state** vs **initial state** in the simulator: the simulator starts at initial; **Reset** returns to initial and clears queue/log/steps.
- **Event:** a name posted to the simulator. **Post** enqueues; **Step** dequeues one and applies it. Event names are matched **exactly, case-sensitively**.
- **Eventless / ε transition:** a transition with a blank event. With an empty queue it's taken automatically; an unmatched event also falls back to an eventless transition if one exists; otherwise the event is **ignored**. (`FsmSimulator.FindEpsilonTransition`.)
- **Guard:** `[condition]` after the event. **Recorded and logged, not evaluated.**
- **Actions:** `entry / ...`, `exit / ...`, transition `/ action`. **Recorded and logged, not executed.**
- **Terminal state:** no outgoing transitions; **Run** and **Auto** stop there.
- **Deterministic ordering:** transitions are checked in **declaration order**; first match wins. Layout is a deterministic **layered** graph (top-to-bottom or left-to-right).

---

## 4. The DSL (language reference, accurate to `FsmParser.cs`)

Header (must be first non-comment line; `//` line comments allowed before/inside/after; nothing but comments/whitespace after closing brace):

```text
fsm MachineName { ... }
```

- **Machine name** and **state names**: `[A-Za-z_][A-Za-z0-9_]*`. No spaces, no dashes.
- **States:** `state Name`, optional quoted description `state Name: "text"` (also **curly quotes** `“…”`), optional block `{ ... }` containing `entry / ...` and `exit / ...` lines (multiple allowed, order preserved). Blank + comment lines ignored.
- **Initial:** `[*] --> Name`. One only; target must be a declared state.
- **Transitions:** `From --> To : event [guard] / action`.
  - event optional (blank ⇒ eventless ε);
  - at most **one** guard `[...]`, non-empty, placed after the event;
  - action after `/`; **brackets inside action text are not guards** (e.g. `set(items[0])`); `/` inside action is fine;
  - "compact" form `To:event` inside a transition target is rewritten correctly on rename (`A --> B : ev` vs `A --> B:ev`).
- **Live issues** (not silently fixed): empty source; missing header; content before header; unexpected content after closing `}`; unrecognized statement; state-block errors; missing `}`; duplicate state; missing initial; unknown source/target; only-one-initial; only-one-guard; empty guard; malformed guard. Issues carry `severity`, `message`, `line`, `column`. **Parsing never throws**; a transient syntax error while typing keeps the **last valid** machine + running session alive. Source: `src/PlayState.Core/Parsing/FsmParser.cs`, `src/PlayState.Core/Models/ParseIssue.cs`.

Example (the auto-created starter machine, `WorkspaceViewModel.StarterMachine`):

```text
fsm TrafficLight {
  [*] --> Red

  state Red: "Stop signal" {
    entry / turn_on_red()
    exit / turn_off_red()
  }
  state Yellow
  state Green

  Red --> Green : timer_expired
  Green --> Yellow : timer_expired
  Yellow --> Red : timer_expired
}
```

### The built-in example FSMs (not authentication!)

Five parser-tested machines in `src/PlayState.Core/Examples/FsmExampleLibrary.cs`, seeded **once** into the workspace (never recreate deleted, never overwrite your edits; seeding flag persisted): **Login**, **SignUp**, **AdminSignIn**, **PasswordReset**, **TwoFactorSignIn**. They are *FSM demos only*; no real credentials are checked. Seeded with color and with saved event routes covering every distinct simple path + loop-closing transitions; a **Default flow** is generated for any valid machine. Route seeding is persisted so deleted routes stay deleted. (`src/PlayState.Core/Storage/WorkspaceState.cs`.)

---

## 5. The simulator semantics (exact, from `FsmSimulator.cs`)

State: `CurrentState`, FIFO `Queue`, `StepCount`, `Log` (**bounded to last 500 entries**). Deterministic.

- **Post(event):** trim; reject empty; enqueue; log "Queued event". State unchanged until Step.
- **Step()** with **non-empty queue:** dequeue one event `e`. Find first transition `From == current && Event == e` (ordinal, case-sensitive).
  - **Match:** `ApplyTransition`. `StepCount++`.
  - **No match:** if an eventless transition exists, log "Ignored … following ε" and apply it; else log `Ignored` ("no matching transition"); event consumed; state unchanged.
- **Step()** with **empty queue:** apply an eventless transition if present; else log "No queued event to step."; no-op.
- **ApplyTransition order:** log **Guard** (recorded, not evaluated) → log **Exit** actions of `from` → `CurrentState = to` → `StepCount++` → log **Action** (transition) → log **Entry** actions of `to` → log **Transition**. Connector highlight targets the exact transition (guard/action identity) in the graph.
- **Reset:** clear queue + log; `StepCount = 0`; back to initial; log "Reset"; re-log initial entry actions. **Clear log** clears log only. **Jump to / SetCurrentState:** move to any *declared* state; **clears queue**; rejects unknown; logs; logs entry actions (not counted as a step). 
- **Run** (timer, `SpeedMs`, min 50 ms): each tick, if queue non-empty → Step; else if eventless available → Step; else **post the first declared outgoing event** (in Auto mode, wait for auto event); stop at terminal. **Pause** stops.
- **Auto events** (`IsAuto`, `PeriodMs`, min 100 ms): comma-separated cycle; repeats; **waits for Run**; **never builds a backlog while paused**; queued events drain first; stops at terminal. Editing the cycle pauses Auto events (focusing the cycle field turns it off; re-enable to resume); clearing it turns Auto off. Saved cycles per machine.
- **Editing DSL while simulating:** `UpdateDefinition` **keeps** current state, queue, steps, log; if current state vanished, move to initial. (`ApplyDefinition`.)
- **Machine switch / delete / invalid machine:** hard boundary via `SetSimulator`; **timers stopped**; no stale state. (Simulator **Reset** clears queue/log/steps but does not itself stop Run/Auto timers.)

### Event log kinds

`Info`, `Transition`, `Ignored`, `Action`, `Guard`. Timestamps; `FromState`/`ToState`/`EventName`; `Guard`/`Action`. Guards/actions are **inspection only**. Simulation **does not** send emails, authenticate, run code, etc.

---

## 6. Graphical editing (`FsmSourceEditor.cs`, `StateEditorWindow`, `StateDialogs`, `GraphView`)

The graph is a WPF **Canvas** renderer (`GraphView.xaml.cs`). State cards; colored accent; active state highlight + connector glow; **orthogonal refined routing** (adjacent straight, arcs around blocked/stacked, backward outer lane, forward S-curves, flush arrowheads; labels dodge cards and each other).

- **Add state** dialog: name, description, entry/exit actions, color, **mark initial**, **connections** (other state, event [blank=ε], guard, action, direction in/out). New states aren't forced standalone.
- **Edit state:** rename (rewrites **all** references incl. `[*]`, `From`, `To`, compact `Target:event`, preserves unrelated transitions; renames metadata keys), description, actions, color, initial, **replace transitions** (remove + re-add this state's connections, keep others), delete (remove state + incident transitions; refuse deleting last state; if deleting initial, promote first remaining; keep ≥1 state). Comments/formatting/indentation/line-endings preserved; only owned lines rewritten.
- **Color:** palette (`StateColorPalette`) + custom colors; unknown/custom colors preserved; per-machine `stateColors`.
- **Drag** a state; position persisted per machine (`statePositions`, canvas coords); **Auto layout** clears; **TB/LR toggle transposes** saved positions; keyboard: Tab, Enter options, Space jump, Ctrl+arrows; resizable splitters; zoom (wheel/keyboard, anchored to viewport center, 0.5–2.5, persisted); pan.
- **Click** a card = jump simulator (deferred so double-click-to-edit isn't hijacked); right-click menu; double-click edit.

---

## 7. Architecture (project boundaries + data flow)

Two product projects + one test project (`PlayState.slnx`, `.slnx` XML solution):

```
PlayState.slnx
├── src/PlayState.Core      (net10.0, NO WPF; pure C#)
│   ├── Models/             FsmDefinition/State/Transition, FsmDocument, LocalAccount,
│   │                       WorkspaceState/AppSettings, ParseIssue/ParseResult, SimulationLogEntry,
│   │                       StateColorPalette, StatePosition
│   ├── Parsing/FsmParser   line-oriented regex matcher; live issues; never throws
│   ├── Editing/            FsmSourceEditor (comment-preserving mutations), StateEdit, StateTransitionEdit
│   ├── Simulation/         FsmSimulator (deterministic; ε; bounded log; jump; update-in-place)
│   ├── Layout/             LayeredLayoutEngine (TB/LR)
│   ├── Security/           ScryptPasswordHasher, LocalAuthService
│   └── Storage/            StoragePaths, JsonFileStore (atomic + .bak + .tmp recovery),
│                           PfpStorage, WorkspaceState
├── src/PlayState.App       (net10.0-windows, WPF, MVVM)
│   ├── MainWindow          WindowChrome custom 44px title bar; view switching via DataTemplates; OnClosing flush
│   ├── ViewModels/         Main (auth gate), Auth, Profile, Workspace, Simulator
│   ├── Views/              AuthView, ProfileWindow, PfpCropWindow, StateEditorWindow,
│   │                       EventCycleNameWindow, WorkspaceView, GraphView, (legacy Login/CreateAccount)
│   ├── Infrastructure/     ViewModelBase, RelayCommand/AsyncRelayCommand, ThemeManager,
│   │                       BooleanConverters, PfpImageLoader, PfpPicker
│   ├── Themes/             SaltPepper.xaml (default), Light.xaml, Dark.xaml
│   └── Assets/playstate.ico
└── tests/PlayState.Core.Tests  (xUnit, net10.0)
```

### Why split Core vs App?

`PlayState.Core` must **not reference WPF**; all logic (parsing, editing, simulation, layout, storage, crypto) is framework-neutral and unit-testable. `PlayState.App` owns all UI (XAML, MVVM, canvas, dialogs, theming). This keeps the hard parts testable and leaves a clean seam for **future code-generation emitters** (`FsmDefinition` is platform-neutral; see `docs/architecture.md` "Extension seam"). Dependency is one-way: App → Core.

### App startup + flow

1. `App.xaml` → `MainWindow`; maximized; `MainViewModel`.
2. **Auth gate** on `account.json`: no account → **sign-up**; `isSignedIn=false` → **sign-in**; `isSignedIn=true` → **workspace**. (`MainViewModel`.)
3. `WorkspaceViewModel`: `JsonFileStore.TryRead` `workspace.json` (recover `.tmp`/`.bak`, validate schema, **never silently overwrite unreadable files**; recovery warning banner; preserve backup on first re-save); create starter `TrafficLight` if empty; `SeedBuiltInExamplesOnce`; parse active; build `FsmSimulator`.
4. Edit `Source` → **re-parse immediately** + **autosave after 400 ms**; pending edits **flushed on close**; failed save **cancels close** + banner.
5. Simulator commands → Core; `SimulatorViewModel.Refresh()` republishes.
6. `GraphView` redraws on definition/layout/theme/colors/positions/active-state/issue changes.
7. **Reset data:** two confirmations; stop timers; delete `account.json`, `account.json.tmp`, `account.bak`, `workspace.json`, `workspace.json.tmp`, `workspace.bak`, `avatars/`; rebuild starter; back to sign-up; partial failure shows exact paths + keeps rest; timers re-armed on failure. (`WorkspaceViewModel.ResetLocalData`.)
8. **Sign-out:** flush pending save; clear `isSignedIn`; back to sign-in. **Profile:** `ProfileWindow` from title-bar avatar.

---

## 8. Local accounts, profile, security (`LocalAuthService`, `ScryptPasswordHasher`, `PfpStorage`)

**Honest scope first:** this is a *local app lock*, not a security boundary against someone with your OS account. No server; no token; no session object. The model authenticates you *to the app*; it does **not** protect FSM data at rest with encryption. State clearly:

- **Single local account** per machine (`account.json`); **required** to enter workspace.
- **First run → sign-up;** returning → sign-in; signed-in persists until explicit **Sign out** / **Reset data**.
- **Sign-up:** username; **email (required, validated** simple regex `^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$`); password ≥ 8 + confirm; optional profile picture; optional "has team" + team name + role. Scrypt work on `Task.Run`.
- **Sign-in:** **username (exact, case-sensitive) OR email (case-insensitive)** + password. **Generic error** (no user enumeration). Wrong password clears field.
- **Password hashing:** `scrypt$N$r$p$base64(salt)$base64(key)`, **N=131072, r=8, p=1, 16-byte salt, 32-byte key**, **fixed-time compare**; **verification uses stored parameters** (future cost raises don't break old accounts); caps on N/r/p prevent corrupt-file DoS; **no plaintext ever written or logged**; fields cleared on success. Library: **BouncyCastle.Cryptography 2.7.0**. RFC 7914 tested. (`src/PlayState.Core/Security/ScryptPasswordHasher.cs`.)
- **Profile modal:** edit username/email/team; change password (verify current; ≥8; confirm); sign out; **schema v1→v2** upgrade-on-write.
- **Profile picture:** local file; **copied** into `%APPDATA%\PlayState\avatars\pfp.<ext>`; allowed `.png .jpg .jpeg .bmp .gif .tif .tiff .ico`; styled **1:1 circular cropper** (drag + zoom; renders **square 1024×1024 PNG with circular transparent corners**; temp deleted); **remove** returns to **generated initials**; title bar shows pfp or initial. **No network.** (`PfpPicker`, `PfpCropWindow`, `PfpStorage`, `PfpImageLoader`.)
- **`LocalAccount` (schema v2):** `schemaVersion`, `username`, `email`, `passwordHash`, `pfp`, `teamName`, `teamRole`, `isSignedIn`, `createdAt`, `updatedAt`. `email` required for new accounts; `pfp` app-owned path. Legacy v1 loads. `HasTeam`, `PfpInitial`, `HasPfp`.
- **No password recovery.** Only **Reset data** (two confirmations) deletes account + workspace. 
- **Reads** use primary `account.json` only; **`account.bak` never resurrects** signed-out/deleted accounts. `account.json` written **atomically** (`.tmp` → `.bak` → move; `.tmp` cleaned).
- **Secrets hygiene:** no plaintext pw; no API keys/tokens in source; no network; sign-up clears secrets; scrypt `Task.Run`. The built-in "auth" FSMs are **not** this; they demo FSMs.

---

## 9. Local persistence (`JsonFileStore`, `StoragePaths`, `WorkspaceState`, `FsmDocument`)

**Everything under `%APPDATA%\PlayState\`; no env vars; no network; no DB.**

| File | Content |
| --- | --- |
| `account.json` | `LocalAccount`; required. |
| `account.json.tmp` / `account.bak` | atomic staging / one-gen backup; **not read** for account. |
| `workspace.json` | `WorkspaceState`. |
| `workspace.json.tmp` / `workspace.bak` | staging / one-gen backup; **read** as recovery for workspace. |
| `avatars/pfp.<ext>` | app-owned pfp copies. |

**`WorkspaceState` (schemaVersion=1):** `machines`, `activeMachineId`, `settings`, `builtInExamplesAdded`. **`AppSettings`:** `theme`=`SaltPepper`, `layoutDirection`=`TB`, `zoom`=1.0 (0.5–2.5). **`FsmDocument`:** `id`, `name`, `source` (truth), `updatedAt`, `stateColors`, `statePositions`, `savedEventCycles`, `defaultEventCycleSeeded`, `exampleEventRoutesSeeded`. `Normalize()` fills nulls; `IsSupported` validates schema + no null machines + names/sources; corrupt JSON → `InvalidDataException`, **not silently replaced**.

**Atomic write:** serialize → `*.tmp` → copy current→`*.bak` → move temp into place → **finally delete temp**; `preserveBackup` on recovery re-save. **Recovery `TryRead` order:** primary → complete `*.tmp` → `*.bak`, with warnings; validator rejects bad shape/schema; unreadable original **left untouched**; never silently overwritten; **close-time save cancellation + retry**. **Import/export:** `.fsm` (raw DSL) / `.json` (`FsmDocument`, atomic write); **validate before adding**; unique names; fresh GUID; sanitize export filename; errors in message box. **Machine names** unique; starter `TrafficLight`.

---

## 10. UI / UX details worth mentioning

- **Custom title bar** (`WindowChrome`, 44px, no native caption): app mark, name, active machine, `LOCAL · <user>`, pfp button, min/max/close; drag, double-click maximize, system menu; safe `FitToWorkArea`. Themed; **WCAG AA measured**. `docs/visual-identity.md`.
- **Three themes**, switchable, persisted; default **Salt & Pepper**; **Salt & Pepper Light** paper-white; **Classic navy**. `ThemeManager` swaps merged dictionaries; re-measured contrast. Full token table in `docs/visual-identity.md`.
- **Resizable splitters**; keyboard accessibility; focus rings; no automated UI tests (manual/UIA smoke documented honestly in `docs/testing.md`).
- **Starter `TrafficLight`;** sample + examples; autosave; recovery/save/load warning banners.
- **`dev/`** contains my original standalone **HTML/CSS/JS clickable prototype** of the workspace (not shipped; gitignored; design reference for palette/naming). `dev/demo fsm` sample. The shipped app is the WPF rewrite. *This document lives in `dev/demo/`.*
- **Icon** generated by `tools/build-icon.ps1` (16/24/32/48/64/256).

---

## 11. What is NOT done (honesty section — please probe here)

**Simulation/modeling limits**

- Guards **not evaluated**; actions **not executed**; no user-code execution; no external effects; no async behavior inside the machine; **no timers in DSL** (only UI auto-play timers); **no choice/fork/join, no hierarchical/sub states, no parallel regions**; deterministic only; first-match-wins; case-sensitive event names; eventless ε supported; log capped at 500.
- No model checking / verification / reachability proofs / lint beyond syntax; no temporal logic; no SCXML/UML export; no test generation from the FSM. (Auto-route generation for demo cycles is not verification.)

**Product limits**

- **No code generation** yet (platform-neutral seam only; "future TDAIM" note; prototype in `dev/` had a mock). **Windows-only** WPF. **Local-only**: no sync/cloud/multi-user/multi-device; **single account**. **No password recovery**. Not an authenticator. No encryption-at-rest of workspace. No plugins/extensions. No undo/redo in DSL editor (rely on source control); no CLI; no accessibility audit beyond measured contrast + keyboard support; no CI/CD; installer **unsigned** (SmartScreen); no auto-update; no MSIX; no crash telemetry.
- **English UI**, no localization. App is **0.2.0**; `v1` references in docs describe the DSL/product scope, not the app version number.

**Known engineering notes** (transparency): legacy `LoginView`/`CreateAccountView` + view models are still compiled + registered but unused; generated `*_wpftmp.csproj` artifacts appear during WPF builds (gitignored); `dev/` prototype is gitignored; `PlayState.Core.Tests` count is exact (105) as of this version.

---

## 12. Testing & quality gates (`docs/testing.md`)

**xUnit** on `PlayState.Core.Tests`; **Core** logic tested; UI not unit-tested (documented manual smoke).

- **Exactly 105 tests, 0 failed, 0 skipped** on `dotnet test PlayState.slnx`. `dotnet test PlayState.slnx --no-build --no-restore` in CI/local.
- **0 warnings / 0 errors** Debug + Release. **No vulnerable packages** (`dotnet list PlayState.slnx package --vulnerable --include-transitive`). Secret-scan. 
- **Per-file coverage** (see `docs/testing.md`): parser (incl. ε, guards, quotes, columns, trailing, dup), simulator (ε, ignore, jump, bounded, actions/guards-recorded, terminal, self-loop, reset), `FsmSourceEditor` (add/update/rename/compact-target-on-rename/add-state connections/delete/initial/cleanup/last-state/invalid/comment-preserve), scrypt (RFC7914, roundtrip, wrong, malformed, caps), `JsonFileStore` (atomic, temp-cleanup, backup, crash-recovery, preserve-backup, missing, corrupt, schema, null, positions, normalize, **no backup resurrection**), `StatePosition`, `LocalAuthService`, `LocalAccountProfileTests` (v1→v2, session persistence + sign-out, username/email, profile update, password change, pfp import/replace/clear + type rules, email validation), `FsmExampleLibrary`.
- **Rule:** parser/simulator/storage/crypto fixes require a regression test.
- **Measured WCAG AA** contrast tables (3 themes). Manual UIA/synthetic-input smoke documented; not claimed as automated. `docs/testing.md` lists explicit N/A.

---

## 13. Build, run, deploy (`docs/development.md`, `docs/deployment.md`)

**Prereqs:** .NET **SDK 10.0.404**, WindowsDesktop 10.0.15, Windows 10 22631 (verified); no Node/Rust.

```powershell
dotnet restore PlayState.slnx
dotnet build PlayState.slnx            # or -c Release
dotnet test PlayState.slnx
dotnet run --project src/PlayState.App
```

**Artifacts:** framework-dependent `…\bin\Release\net10.0-windows\PlayState.App.exe`. **Self-contained x64 installer** (Inno Setup 6): `dotnet publish … -r win-x64 --self-contained true -o artifacts\publish\win-x64`; `ISCC.exe /DAppVersion=0.2.0 installer\PlayState.iss` → `artifacts\installer\PlayState-Setup-0.2.0-win-x64.exe`; **per-user, no admin, bundles .NET, optional desktop shortcut, leaves `%APPDATA%\PlayState\` on uninstall, unsigned.** Release: tag `v0.2.0`, attach installer. **Icon** via `tools/build-icon.ps1`. No CI.

---

## 14. Suggested live demo script (5 minutes)

1. **Launch** (installer or `dotnet run`). Note maximized; **first-run sign-up** → create local account (email + ≥8 pw; optional pfp → cropper; optional team). Point at `%APPDATA%\PlayState\account.json` (hash only). 
2. **Workspace:** starter `TrafficLight` + 5 examples; resizable panes; theme toggle; `LOCAL · you`.
3. **DSL:** show `state Red: "Stop signal" { entry/exit }`, `[*]`, transitions; **introduce a typo → live issue with line/column; state stays**; fix.
4. **Graph:** drag a state; **Auto layout**; **TB/LR**; add state via dialog (with connection); rename → references rewritten; recolor; set initial; delete.
5. **Simulate:** **Reset** → `Red`; **Post `timer_expired`** + **Step** → `Green`; event **ignored** example; **ε** example (blank-event transition); **guard recorded not evaluated**; **action recorded**; **Jump to**; **Run** + **Pause** + speed; **Auto** + **Period** + saved **Default flow**; **Clear log**. Show event log + connector glow.
6. **PasswordReset** example walkthrough (`submit_request → request_accepted → open_reset_link → token_valid → password_saved`).
7. **Profile:** pfp cropper; change password; sign out; sign in with **email**. 
8. **Persistence:** edit → `workspace.json` updated; close/reopen restores; show `.bak`.
9. **Reset data** (two confirms) → back to sign-up; show files removed.
10. **Scope:** reiterate guards not executed, no codegen, no network, single local account.

---

## 15. Likely professor questions → honest answers

**Q: Isn't this just a toy?** It's a deliberately-scoped *teaching + modeling* tool with a rigorous, tested core (parser/simulator/storage/crypto) and honest non-goals. The value is clarity + correctness of FSM semantics + privacy, not feature breadth. 

**Q: Why WPF on .NET 10 for a school project?** Modern C#, strong typing, MVVM, mature desktop; .NET 10 latest LTS-era; self-contained installer ships runtime. Core is UI-free for testability. 

**Q: Why your own DSL instead of Mermaid/SCXML?** Small, forgiving, line-oriented grammar tuned to FSMs; live issues; comment-preserving round-trip; easier to teach; Oxidate-inspired. Trade-off: not a standard interchange format. 

**Q: Are guards/actions real?** No. Parsed, displayed, logged; explicitly "recorded but not evaluated/executed." The machine models control flow only. Non-goal documented. 

**Q: Is the "sign-in" real security?** No claim of that. Local app-lock; scrypt password hashing done correctly; no plaintext; no network; **not** an authenticator; no at-rest encryption; reset is destructive. Threat model = local user. 

**Q: How deterministic?** Pure reducer; declaration-order matching; no randomness/time in Core simulator; eventless; bounded log. 

**Q: Concurrency?** UI thread + `Task.Run` for scrypt; `DispatcherTimer`s; atomic file writes; no shared mutable Core globals; Core itself isn't thread-safe (not required). 

**Q: Data loss?** 400 ms autosave + flush on close + close-cancel on save failure; atomic writes; `.bak` + `.tmp` recovery; recovery warnings; reset requires double confirm; reset failure keeps files. 

**Q: Why 105 tests / what's not tested?** Core logic heavily; UI verified manually (documented), no automated UI suite; honest in `docs/testing.md`. 

**Q: Roadmap?** Code-generation emitters (C# first, then Flutter/Kotlin/Java) from `FsmDefinition`; richer simulation (guard/action eval in a sandbox), hierarchical states, model checking; accessibility/localization; signed installer + auto-update; **not** cloud/team features. `docs/product.md` "Future direction". 

**Q: Prior work / sources?** Original implementation; inspiration Oxidate; BouncyCastle for scrypt; WPF/.NET; MIT license. No code copied from Oxidate. `dev/` is my own prototype. 

**Q: What would you do differently / biggest risks?** Larger test corpus + property tests for parser; snapshot tests for layout; undo/redo; fuzzing recovery; not relying on manual UI smoke; separating "recorded actions" UI more explicitly; accessibility audit. 

**Q: Did you use AI?** (Answer honestly yourself — this doc intentionally doesn't claim anything.) 

---

## 16. Key files to open live (fast navigation)

- **Parser:** `src/PlayState.Core/Parsing/FsmParser.cs`
- **Simulator:** `src/PlayState.Core/Simulation/FsmSimulator.cs`
- **Editor:** `src/PlayState.Core/Editing/FsmSourceEditor.cs`, `StateEdit.cs`, `StateTransitionEdit.cs`
- **Examples:** `src/PlayState.Core/Examples/FsmExampleLibrary.cs`
- **Persistence:** `src/PlayState.Core/Storage/JsonFileStore.cs`, `StoragePaths.cs`, `WorkspaceState.cs`, `PfpStorage.cs`
- **Auth/security:** `src/PlayState.Core/Security/LocalAuthService.cs`, `ScryptPasswordHasher.cs`, `src/PlayState.Core/Models/LocalAccount.cs`
- **Shell:** `src/PlayState.App/MainWindow.xaml(.cs)`, `ViewModels/MainViewModel.cs`, `AuthViewModel.cs`, `ProfileViewModel.cs`, `WorkspaceViewModel.cs`, `SimulatorViewModel.cs`, `Views/GraphView.xaml.cs`, `Views/AuthView.xaml`, `Views/ProfileWindow.xaml`, `Views/PfpCropWindow.xaml.cs`
- **Theming:** `src/PlayState.App/App.xaml`, `Infrastructure/ThemeManager.cs`, `Themes/*.xaml`
- **Tests:** `tests/PlayState.Core.Tests/*.cs`
- **Packaging:** `installer/PlayState.iss`, `tools/build-icon.ps1`, `PlayState.slnx`
- **Docs:** `README.md`, `docs/README.md`, `docs/product.md`, `docs/architecture.md`, `docs/development.md`, `docs/configuration.md`, `docs/simulation-guide.md`, `docs/testing.md`, `docs/deployment.md`, `docs/visual-identity.md`, `docs/changelog.md`

---

*Prepared for discussion. Version 0.2.0. Corrections welcome.*
