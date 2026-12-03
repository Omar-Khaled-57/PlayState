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
│   ├── ViewModels/             # Main, Workspace, Simulator; Login/CreateAccount deferred
│   ├── Views/                  # Workspace and Graph canvas; auth views retained
│   ├── Infrastructure/         # MVVM base, commands, theme switching
│   ├── Themes/                 # SaltPepper.xaml, Light.xaml, Dark.xaml
│   └── Assets/playstate.ico    # generated multi-resolution app icon
└── tests/PlayState.Core.Tests  # xUnit
```

## Entry point and flow

1. `App.xaml` starts `MainWindow`.
2. `MainWindow` creates `MainViewModel` and hosts a `WindowChrome`-backed custom title bar.
3. `MainViewModel` opens `WorkspaceViewModel` immediately; `account.json` is read only when present to show a display name.
4. `WorkspaceViewModel` loads `workspace.json` (or creates a sample machine), parses the active machine, and builds an `FsmSimulator`.
5. Editing `Source` re-parses immediately and schedules an autosave after 400 ms.
6. Simulator commands mutate the Core simulator; `SimulatorViewModel.Refresh()` republishes the log and current state to the UI.
7. `GraphView` subscribes to definition, layout direction, theme, state colors, manual positions, and active-state changes and redraws the Canvas.
8. `Reset data` confirms twice, stops the pending autosave and simulator timers, then deletes local files. It rebuilds the workspace only when every deletion succeeds. Partial failures are reported with exact paths and leave the remaining files untouched.

## Storage boundary

All local files live under `%APPDATA%\PlayState\`:

| File | Content |
| --- | --- |
| `account.json` | Optional username, scrypt hash string, creation time (not gating launch yet) |
| `workspace.json` | Machines, active machine id, theme, layout direction, zoom, state colors and positions |
| `workspace.bak` | One-generation backup of the previous workspace |

`JsonFileStore.WriteAtomic` writes `*.tmp`, copies the previous file to `*.bak`, then moves the temp file into place. A failed write removes its temporary file. If the process stops mid-write, `TryRead` tries the primary file, a complete leftover temporary file, and then `*.bak`. A corrupt JSON file raises `InvalidDataException` instead of being silently replaced.

## Security boundary

- Password hash format: `scrypt$N$r$p$base64(salt)$base64(key)`
- Verification uses the stored parameters and `CryptographicOperations.FixedTimeEquals`
- No plaintext password is written to disk or logged
- The sign-in gate is disabled in the shell; Core auth remains available for the final increment
- Import validates DSL text before adding a machine
- Reset data requires two confirmations before any file deletion

## Extension seam for future code generation

`FsmDefinition` contains only platform-neutral states, transitions, events, guards, and actions. It has no WPF or C#-specific runtime types. A future `ITargetEmitter` can map this model to one target at a time without touching the parser or simulator.

## Sources

- [`../src/PlayState.Core/`](../src/PlayState.Core/)
- [`../src/PlayState.App/`](../src/PlayState.App/)
- [`../tools/build-icon.ps1`](../tools/build-icon.ps1)
