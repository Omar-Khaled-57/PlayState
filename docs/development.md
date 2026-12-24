# Development

## Prerequisites

Verified on this machine:

- .NET SDK `10.0.404`
- .NET WindowsDesktop runtime `10.0.15`
- Windows 10 build `22631`

No Node.js, pnpm, or Rust toolchain is required.

## Commands

Run from the project root (`D:\Pimp my hub\PlayState`):

```bash
dotnet restore PlayState.slnx
dotnet build PlayState.slnx --no-restore
dotnet test PlayState.slnx --no-build --no-restore
dotnet run --project src/PlayState.App
```

Regenerate the multi-resolution icon after changing the mark:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File tools/build-icon.ps1
```

## Structure and conventions

- `PlayState.Core` must not reference WPF. Parser, simulator, layout, storage, and crypto stay framework-neutral.
- `PlayState.App` owns all UI concerns: XAML views, MVVM view models, Canvas rendering, dialogs, and theme switching.
- View models derive from `ViewModelBase`; commands are `RelayCommand` / `AsyncRelayCommand` in `src/PlayState.App/Infrastructure/`.
- The auth and profile view models run scrypt work on `Task.Run`; the shell shows the auth page until a local account is signed in.
- Built-in workflow samples are kept in `PlayState.Core.Examples`; each sample is parser-tested before it is offered in the workspace.
- Custom window chrome uses `shell:WindowChrome`; title-bar controls set `IsHitTestVisibleInChrome` so dragging still works elsewhere.
- Persisted models are versioned (`SchemaVersion`) and written through `JsonFileStore.WriteAtomic`.
- Comments explain why, not what. Public APIs and non-obvious invariants are documented.

## Adding a feature

1. Add behaviour to `PlayState.Core` first, with xUnit coverage. For state or persisted-field changes, follow [Planning a state change](#planning-a-state-change) below.
2. Expose it through a view model in `PlayState.App`.
3. Update the relevant view only after the Core tests pass.
4. Re-run build + tests; re-audit every caller, state read, and UI binding affected by the change.

## Planning a state change

Start with the [State management](./state-management.md) ownership map and invariants. For any new state or persisted field, write down the contract before coding:

1. **Which layer owns it?** Core persisted model (`FsmDocument` / `WorkspaceState`), Core runtime (`FsmSimulator`), or view-model UI state?
2. **Authoritative or derived?** If derived, name the single path that refreshes it (`Parse()`, a `*Version` invalidation counter, or `SimulatorViewModel.Refresh()`).
3. **Who mutates it, and atomically with what?** Related changes must stay coupled (e.g. `Source` → `Parse()` → debounced autosave); no second source of truth.
4. **What invalidates the UI, and what happens on close / sign-out / recovery?** Check property notifications, `Issues`, `RaiseCanExecuteChanged`, `FlushPendingSave()`, and `Normalize()` backfill.

### Change checklist

1. Core model + `SchemaVersion` / `IsSupported` / `Normalize()` — idempotent defaults so older `workspace.json` files still load.
2. Core logic + xUnit coverage for parse/sim/storage/crypto paths (see [Testing](./testing.md)).
3. View-model exposure + `SaveWorkspace()` / debounce path — views never write files directly.
4. XAML binding + command `RaiseCanExecuteChanged` / derived property notifications where needed.
5. Docs: [State management](./state-management.md) ownership table, [Architecture](./architecture.md), and [Configuration](./configuration.md) if the on-disk shape changes.
6. Audit cycle: `AUDIT → IDENTIFY → FIX → RE-AUDIT (blast radius) → VALIDATE`, one issue at a time.

### Worked example — a persisted per-machine flag

`FsmDocument` (property + default) → `WorkspaceState.Normalize()` (backfill for existing machines) → `WorkspaceViewModel` (property + `SaveWorkspace()` trigger + notification) → view binding → `JsonFileStoreTests` / new xUnit round-trip test → [Configuration](./configuration.md) + [State management](./state-management.md) → build + test + secret/vulnerability scan.

Contrast with a **derived** value such as graph layout: no new JSON field is needed when it can be recomputed from `Source`, `StatePositions`, and `AppSettings.LayoutDirection`.

### Common pitfalls

- Two sources of truth: mutating a parsed `FsmDefinition` instead of editing `Source` and re-parsing.
- Mutating the shared `Machines` collection without calling `SaveWorkspace()`.
- Treating a transient parse error as a hard machine switch (it must keep the live simulator session).
- Bypassing `FlushPendingSave()` on close or sign-out, losing debounced edits.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| No sign-in screen appears | Expected on a signed-in session: a persisted `isSignedIn=true` account opens straight to the workspace. Use **Sign out** in the profile modal or **Reset data** to return to sign-in/sign-up. |
| Title-bar buttons do nothing | Check that the `Click` handlers are wired in `MainWindow.xaml.cs` and that the controls have `IsHitTestVisibleInChrome="True"`. |
| Workspace looks empty | A sample `TrafficLight` machine is created when `workspace.json` has no machines. |
| Need another sample flow | Select it in the **Workspace** machine selector. Built-in examples are added once to existing workspaces and are not recreated if deleted. |
| JSON fails to load | `TryRead` falls back to a complete `workspace.json.tmp`, then `workspace.bak`, and shows a recovery warning. If no copy is usable, the original file is left untouched and the warning explains what happened. |
| Theme does not change immediately | Theme switching swaps merged resource dictionaries; the graph redraws on `WorkspaceViewModel.Theme`. |
| A recent edit disappeared | Autosave is delayed, but `MainWindow.OnClosing` flushes pending edits. Check the save warning banner for write failures. |
| Import or export reports an error | The file dialog accepts `.fsm` / `.json`; read and write errors are now reported in a message box instead of crashing. |
