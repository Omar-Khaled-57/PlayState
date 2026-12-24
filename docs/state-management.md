# State management

PlayState has two different kinds of "state" that are easy to confuse: the **FSM being simulated** and the **app's own UI/persistence state**. This guide maps who owns each piece, how data flows between layers, and which invariants must hold when you add a feature. For the project layout and stack, see [Architecture](./architecture.md).

## Two meanings of "state"

| Vocabulary | Meaning | Owner | Example |
| --- | --- | --- | --- |
| FSM / domain state | The active state of the machine under simulation | `FsmSimulator.CurrentState` (`../src/PlayState.Core/Simulation/FsmSimulator.cs:58`) | `Locked`, `Unlocked` |
| DSL source | Authoritative text of one machine | `FsmDocument.Source` (`../src/PlayState.Core/Models/FsmDocument.cs:16`) | `fsm Door { ... }` |
| Derived model | Parsed result, recomputed from DSL text | `FsmDefinition` (`../src/PlayState.Core/Models/FsmDefinition.cs:7`), `WorkspaceViewModel.Definition` | States, transitions, `InitialState` |
| UI / view-model state | What the screen currently shows | View models in `../src/PlayState.App/ViewModels/` | `SelectedMachine`, `Source`, `Issues`, `Simulator.IsRunning` |
| Persisted state | JSON on disk under `%APPDATA%\PlayState\` | `WorkspaceState` / `LocalAccount` via `JsonFileStore` | `workspace.json`, `account.json` |
| Session state | Whether the local account is signed in | `account.json` `isSignedIn`, reflected by `MainViewModel.IsSignedIn` | `MainViewModel.Workspace is not null` |

`FsmSimulator.CurrentState` is **simulated machine state**, not WPF state. The simulator lives in Core and has no idea a UI exists; `SimulatorViewModel` publishes its state to the view.

## Ownership map

| Owner | Owns | May mutate | Persisted? | Source |
| --- | --- | --- | --- | --- |
| `MainViewModel` | Shell/auth gate, `WorkspaceViewModel` lifetime | `CurrentView`, `Workspace`, account session via `LocalAuthService` | `account.json` (sign-in/out) | `../src/PlayState.App/ViewModels/MainViewModel.cs:15` |
| `AuthViewModel`, `ProfileViewModel` | Sign-in / sign-up / profile form state | Local account via `LocalAuthService` | `account.json` | `../src/PlayState.App/ViewModels/AuthViewModel.cs`, `ProfileViewModel.cs` |
| `WorkspaceViewModel` | Loaded `WorkspaceState`, active document, parse result, autosave, settings | `Machines` (shared collection), `Source`, `Definition`, `Issues`, `SelectedMachine`, `Theme` / `TopToBottom` / `Zoom`, warnings | `workspace.json` via `SaveWorkspace()` | `../src/PlayState.App/ViewModels/WorkspaceViewModel.cs:20` |
| `SimulatorViewModel` | Live simulation UI (`EventText`, `AutoEvents`, `IsRunning`, timers, log presentation) | Delegates transitions to `FsmSimulator` | No | `../src/PlayState.App/ViewModels/SimulatorViewModel.cs` |
| `FsmSimulator` (Core) | `CurrentState`, event queue, `StepCount`, bounded `_log` (500 entries) | Only via `Post`, `Step`, `Reset`, `SetCurrentState`, `UpdateDefinition` | No | `../src/PlayState.Core/Simulation/FsmSimulator.cs:10` |
| `WorkspaceState`, `FsmDocument` (Core) | Persisted shapes; `Source` is the single source of truth | `Normalize()`, `SeedBuiltInExamplesOnce()` | Yes | `../src/PlayState.Core/Storage/WorkspaceState.cs:14`, `../src/PlayState.Core/Models/FsmDocument.cs:7` |

## Core data flow 1 — editing DSL

```text
Source setter (WorkspaceViewModel.cs:542)
  -> SelectedMachine.Source + UpdatedAt          (authoritative document)
  -> Parse() (WorkspaceViewModel.cs:673)         (Issues rebuilt, then Definition)
  -> Simulator.ApplyDefinition(...)              (keeps session on transient error)
  -> _saveTimer (400 ms debounce)
  -> SaveWorkspace() (WorkspaceViewModel.cs:1228)
  -> JsonFileStore.WriteAtomic(workspace.json)
```

- `Issues` is always cleared and refilled **before** `Definition` is updated, so the editor never shows diagnostics from an older parse alongside a newer graph.
- `Parse(resetSimulator: true)` is a hard boundary used on machine switch, deletion, and startup: it sets `Definition = null` and calls `Simulator.SetSimulator(null)` so stale runtime state cannot leak into another document.
- `Parse()` (default `resetSimulator: false`) keeps the last valid `Definition` and simulator session when a mid-typing parse fails; `Issues` explains what to fix.

## Core data flow 2 — shell / auth lifecycle

```text
startup -> LocalAuthService.GetCurrentAccount()
  no account                 -> SignUp (AuthViewModel)
  account, !IsSignedIn       -> SignIn (AuthViewModel)
  account, IsSignedIn        -> WorkspaceViewModel
sign-in success              -> OpenWorkspace(account)
SignOut()                    -> FlushPendingSave() -> Simulator.Shutdown() -> _auth.SignOut() -> SignIn
Reset data                   -> stop timers, delete local files, reload starter workspace -> SignUp
```

`ShowAuth()` drops the only reference to `WorkspaceViewModel` (`MainViewModel.cs:98`), which is what releases the workspace autosave timer and simulator timers — there is no separate dispose path for the workspace. `SignOut()` (`MainViewModel.cs:118`) flushes pending edits and stops simulator timers **before** clearing the persisted session; if the flush fails, sign-out aborts so edits are not discarded while the user appears signed out.

## Core data flow 3 — simulation and graph rendering

```text
SimulatorViewModel commands -> FsmSimulator.Post / Step / Reset / SetCurrentState
  -> SimulatorViewModel.Refresh() republishes CurrentState, Log, CanStep, IsTerminal
  -> SimulatorViewModel.PropertyChanged -> GraphView.UpdateActiveState / AnimateTransition
```

`GraphView` (`../src/PlayState.App/Views/GraphView.xaml.cs:117`) redraws on `Definition`, `TopToBottom`, `Theme`, `StateColorsVersion`, `StatePositionsVersion`, and `HasIssues`. `StateColorsVersion` and `StatePositionsVersion` (`WorkspaceViewModel.cs:266`, `:295`) are integer invalidation signals: bumping them forces a Canvas redraw without rebuilding the whole view model or subscribing to every dictionary mutation. `SimulatorViewModel.CurrentState` / `LastTransition` drive active-state highlighting and transition glow separately from full redraws.

## Persistence and recovery rules

`JsonFileStore.WriteAtomic` (`../src/PlayState.Core/Storage/JsonFileStore.cs:95`) writes `*.tmp`, copies the previous primary file to `*.bak` (unless `preserveBackup` is set), then moves the temp file over the primary. A failed write removes its `.tmp`.

`JsonFileStore.TryRead` (`:45`) tries the primary file, a complete leftover `.tmp`, then `*.bak`, using a caller-supplied validator such as `WorkspaceState.IsSupported` (`WorkspaceState.cs:33`). Workspace recovery sets `_preserveBackupOnSave = true` (constructor `:87`) so the first successful save after recovery does not copy the unreadable primary over the only good backup; that flag is cleared only after a successful write (`SaveWorkspace`, `:1241`).

| Behavior | `workspace.json` | `account.json` |
| --- | --- | --- |
| Atomic write + `.bak` | Yes | Yes |
| `TryRead` fallback to `.tmp` / `.bak` | Yes (`LoadWarning`, recovery banner) | No — primary file only; `account.bak` is never used to resurrect a signed-out or deleted account |
| Flush on close / sign-out | `FlushPendingSave()` | `_auth.SignOut()` after successful flush |

`FlushPendingSave()` (`:1203`) checks `_saveTimer.IsEnabled`, `_pendingCloseSave`, and `HasSaveWarning` before writing: closing an untouched session must not overwrite files that recovery deliberately left alone. A failed save sets `SaveWarning` and cancels the close so the edit can be retried.

## Invariants checklist

Rules that must hold whenever state code changes:

1. **DSL text is authoritative; the parsed model is derived.** Never persist `FsmDefinition` or edit parsed objects directly; edit `Source` and re-parse.
2. **Re-parse before reading `Definition` after a source edit.** Go through the `Source` setter or call `Parse()` explicitly.
3. **A transient parse error is not a hard reset.** `Issues` is rebuilt, but the last valid `Definition` and simulator session stay alive.
4. **A machine switch or deletion is a hard reset.** `Parse(resetSimulator: true)` / `Simulator.SetSimulator(null)` clears stale graph and runtime state.
5. **Seeding and normalization are idempotent.** `SeedBuiltInExamplesOnce()` and `Normalize()` (`WorkspaceState.cs:43`, `:74`) backfill defaults without resurrecting deleted examples or overwriting user edits.
6. **All workspace writes go through `SaveWorkspace()`.** Views never write `workspace.json` directly; `_state.Machines` is the same `ObservableCollection` the UI mutates (`:105`), so saving `_state` captures in-place edits.
7. **Close and sign-out flush pending edits.** Neither path may leave a debounced `_saveTimer` pending or silently discard unsaved text.
8. **Never persist unvalidated imports.** Import parses DSL before adding a machine (see `Import()` in `WorkspaceViewModel.cs`).
9. **Preserve backups during recovery.** `_preserveBackupOnSave` is cleared only after a successful write.

## How to plan a state change

1. Identify the layer: Core persisted model (`FsmDocument` / `WorkspaceState`), Core runtime (`FsmSimulator`), or view-model UI state (see [Development](./development.md) for the full recipe).
2. Decide authoritative vs derived. If derived, name the single path that refreshes it (usually `Parse()` or a `*Version` invalidation signal).
3. List every mutation site and make sure related state changes together (e.g. `Source` → `Parse()` → debounced autosave).
4. Decide what invalidates the UI: `SetProperty` / `OnPropertyChanged`, `Issues`, `StateColorsVersion` / `StatePositionsVersion`, or simulator refresh.
5. Check close, sign-out, recovery, and schema backfill (`Normalize()`), then add xUnit coverage for Core paths.

**Worked example — toggling layout direction:** `AppSettings.LayoutDirection` in `WorkspaceState.cs:217` (persisted, default `TB`) → `WorkspaceViewModel.TopToBottom` (`:575`) → `SaveWorkspace()` writes `_state.Settings.LayoutDirection` (`:1236`) → `GraphView` redraws on `TopToBottom` (`GraphView.xaml.cs:120`) → `workspace.json` stores the choice. No new JSON field is needed if a value is derived from `Source`, `StatePositions`, and `LayoutDirection`.

## Do not over-engineer

MVVM with property notification plus derived parsing is deliberate for a single-user offline WPF app. There is no DI container or state-management library: introducing one would add indirection without removing a real bottleneck. Prefer one clear owner per piece of state and explicit seams over generic abstractions.

## Where to look next

- [Architecture](./architecture.md) — projects, entry point, storage and security boundaries
- [Development](./development.md) — verified commands, conventions, state-change recipe
- [Configuration](./configuration.md) — on-disk JSON shapes and settings
- [Testing](./testing.md) — test inventory and measured quality gates
