# Configuration

## Local files

All state lives under `%APPDATA%\PlayState\`. No environment variables are read.

| File | Schema | Written by |
| --- | --- | --- |
| `account.json` | `LocalAccount` (`schemaVersion`, `username`, `email`, `passwordHash`, `pfp`, `teamName`, `teamRole`, `isSignedIn`, `createdAt`, `updatedAt`); required to enter the workspace; schema v1 files still load | `LocalAuthService` |
| `account.json.tmp` | Transient atomic-write staging file for `account.json`; removed after a failed write; account reads never consult it | `JsonFileStore.WriteAtomic` |
| `account.bak` | Previous `account.json`; reset deletes it; account reads never consult it | `JsonFileStore.WriteAtomic` |
| `workspace.json` | `WorkspaceState` (`schemaVersion`, `machines`, `activeMachineId`, `settings`, `builtInExamplesAdded`) | `WorkspaceViewModel` via `JsonFileStore` |
| `workspace.bak` | Previous `workspace.json` | `JsonFileStore.WriteAtomic` |
| `workspace.json.tmp` | Transient atomic-write staging file; removed after a failed write and read only as a crash-recovery candidate | `JsonFileStore.WriteAtomic` |
| `avatars/` | App-owned profile-picture copies (`pfp.<ext>`, e.g. cropped square PNG); the account's `pfp` stores the absolute path; created only when a picture is chosen | `PfpStorage`, `LocalAuthService` |

`StoragePaths` in `src/PlayState.Core/Storage/StoragePaths.cs` is the single source for these paths.

## User settings

Stored in `workspace.json` under `settings`:

| Setting | Default | Meaning |
| --- | --- | --- |
| `theme` | `SaltPepper` | `SaltPepper` (default), `Light`, or `Dark`; applied by `ThemeManager` |
| `layoutDirection` | `TB` | `TB` or `LR`; consumed by `LayeredLayoutEngine` |
| `zoom` | `1.0` | Graph zoom; clamped to `0.5`–`2.5`, persisted on change, restored on launch |

## Machine document

Each entry in `machines` is an `FsmDocument`:

- `id` — GUID
- `name` — display name in the machine selector
- `source` — DSL text, the source of truth
- `updatedAt` — UTC timestamp refreshed on edit
- `stateColors` — optional state-name to color mapping used by graph cards and transition highlights
- `statePositions` — optional state-name to canvas `{ x, y }` mapping for states the user dragged; absent entries fall back to the layered auto-layout
- `savedEventCycles` — named event cycles (`"name: events"` -> comma-separated events); case-insensitive keys
- `defaultEventCycleSeeded` — whether a generated `Default flow` cycle has been seeded
- `exampleEventRoutesSeeded` — whether built-in example routes have been seeded for a built-in machine

The parsed `FsmDefinition` is derived at runtime and is never persisted separately.

## Security notes

- `passwordHash` format: `scrypt$N$r$p$base64(salt)$base64(key)`
- Default parameters: `N=131072`, `r=8`, `p=1`, 16-byte salt, 32-byte key
- No password, API key, token, or connection string is stored in source or build output
- The shell requires a signed-in `account.json`; first launch with no account shows sign-up
- No network configuration exists because the app makes no network calls
- `Reset data` deletes `account.json`, `account.json.tmp`, `account.bak`, `workspace.json`, `workspace.json.tmp`, `workspace.bak`, and the `avatars/` profile-picture folder only after two confirmations, then reloads a starter workspace and returns to first-run sign-up
- If a reset deletion fails, PlayState shows the exact paths and keeps the remaining files; pending autosave and simulator timers stay stopped, and it does not reload a half-deleted workspace
- Pending autosave edits are flushed when the window closes; a failed save cancels the close, stays visible in the workspace banner, and retries on the next close attempt after `%APPDATA%\PlayState\` is made writable again
