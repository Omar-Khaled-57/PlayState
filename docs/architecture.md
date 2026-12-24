# Architecture

## Stack

- WPF application on .NET 10 (`net10.0-windows`)
- Pure C# class library on `net10.0` for all logic
- xUnit test project on `net10.0`
- `BouncyCastle.Cryptography` for scrypt
- System.Text.Json for persistence
- No database, no HTTP client, no ORM

## Projects

```text
PlayState.slnx
├── src/PlayState.Core          # no WPF references
│   ├── Models/                 # FSM, account, workspace, log models
│   ├── Parsing/FsmParser.cs    # line-oriented regex matcher with live issues
│   ├── Editing/                # comment-preserving DSL state mutations
│   ├── Simulation/             # deterministic FSM runtime
│   ├── Layout/                 # layered graph layout
│   ├── Security/               # scrypt hasher + local auth service
│   └── Storage/                # paths, atomic JSON reads/writes, workspace state
├── src/PlayState.App           # WPF shell
│   ├── App.xaml                # merged theme dictionary + shared/title-bar styles
│   ├── MainWindow.xaml         # custom title bar + view switching via DataTemplates
│   ├── ViewModels/             # Main (auth gate), Auth, Profile, Workspace, Simulator (+ legacy Login/CreateAccount view models)
│   ├── Views/                  # Auth page, profile modal, PfpCropWindow, state editor, event-cycle name, Workspace and Graph canvas
│   ├── Infrastructure/         # MVVM base, commands, theme switching, profile-picture picking/loading
│   ├── Themes/                 # SaltPepper.xaml, Light.xaml, Dark.xaml
│   └── Assets/playstate.ico    # generated multi-resolution app icon
└── tests/PlayState.Core.Tests  # xUnit
```

`MainWindow.xaml` registers `DataTemplate`s for `AuthViewModel`, `WorkspaceViewModel`, and the legacy `LoginViewModel` / `CreateAccountViewModel`. Only `AuthViewModel` (unified sign-in/sign-up `AuthView`) is constructed by `MainViewModel`; the legacy `LoginView` / `CreateAccountView` templates remain registered but are not shown.

## Entry point and flow

1. `App.xaml` starts `MainWindow`.
2. `MainWindow` creates `MainViewModel` and hosts a `WindowChrome`-backed custom title bar.
3. `MainViewModel` gates the shell on `account.json`: no account -> sign-up; account + `isSignedIn=false` -> sign-in; account + `isSignedIn=true` -> `WorkspaceViewModel`. Signed-in state persists until explicit sign-out or reset.
4. `WorkspaceViewModel` loads `workspace.json` (or creates a sample machine), parses the active machine, and builds an `FsmSimulator`.
5. Editing `Source` re-parses immediately and schedules an autosave after 400 ms.
6. Simulator commands mutate the Core simulator; `SimulatorViewModel.Refresh()` republishes the log and current state to the UI.
7. `GraphView` subscribes to definition, layout direction, theme, state colors, manual positions, and active-state changes and redraws the Canvas.
8. `Reset data` confirms twice, stops the pending autosave and simulator timers, then deletes local files. It rebuilds the workspace only when every deletion succeeds. Partial failures are reported with exact paths and leave the remaining files untouched.

For state ownership, derived vs persisted data, and the invariants behind these flows, see [State management](./state-management.md).

## Storage boundary

All local files live under `%APPDATA%\PlayState\`:

| File | Content |
| --- | --- |
| `account.json` | `LocalAccount` (`schemaVersion`, `username`, `email`, `passwordHash`, `pfp`, `teamName`, `teamRole`, `isSignedIn`, `createdAt`, `updatedAt`); required to enter the workspace |
| `account.json.tmp` | Transient atomic-write staging file for `account.json`; removed after a failed write and read only as a crash-recovery candidate |
| `account.bak` | One-generation backup of the previous `account.json`; never used to resurrect a signed-out or deleted account (account reads use the primary file only, unlike `TryRead` workspace recovery) |
| `workspace.json` | Machines, active machine id, theme, layout direction, zoom, state colors and positions, `builtInExamplesAdded` |
| `workspace.json.tmp` | Transient atomic-write staging file; removed after a failed write and read only as a crash-recovery candidate |
| `workspace.bak` | One-generation backup of the previous workspace |
| `avatars/` | App-owned copies of profile-picture images (`pfp.<ext>`); the account stores the absolute path |

`JsonFileStore.WriteAtomic` writes `*.tmp`, copies the previous file to `*.bak`, then moves the temp file into place. A failed write removes its temporary file. If the process stops mid-write, `TryRead` tries the primary file, a complete leftover temporary file, and then `*.bak`. A corrupt JSON file raises `InvalidDataException` instead of being silently replaced.

## Security boundary

- Password hash format: `scrypt$N$r$p$base64(salt)$base64(key)`
- Verification uses the stored parameters and `CryptographicOperations.FixedTimeEquals`
- No plaintext password is written to disk or logged
- The sign-in gate is enforced in `MainViewModel`; passwords are scrypt-hashed, never stored in plaintext; profile pictures are copied into `%APPDATA%\PlayState\avatars\`
- Import validates DSL text before adding a machine
- Reset data requires two confirmations before any file deletion

## Extension seam for future code generation

`FsmDefinition` contains only platform-neutral states, transitions, events, guards, and actions. It has no WPF or C#-specific runtime types. A future `ITargetEmitter` can map this model to one target at a time without touching the parser or simulator.

## Sources

- [`../src/PlayState.Core/`](../src/PlayState.Core/)
- [`../src/PlayState.App/`](../src/PlayState.App/)
- [`../tools/build-icon.ps1`](../tools/build-icon.ps1)
