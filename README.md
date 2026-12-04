<p align="center">
  <img src="src/PlayState.App/Assets/playstate.ico" width="88" alt="PlayState app icon">
</p>

<h1 align="center">PlayState</h1>

<p align="center">
  <strong>My first WPF project: a local Windows app for designing, visualizing, and simulating finite-state machines.</strong>
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> &middot;
  <a href="#screenshots">Screenshots</a> &middot;
  <a href="docs/README.md">Documentation</a>
</p>

PlayState turns FSM definitions into an interactive graph you can explore and simulate. It runs locally, with no database, server, or cloud account.

## Screenshots

<p align="center">
  <img src="docs/images/two-factor-salt-pepper.png" width="100%" alt="Two-factor sign-in example in the Salt and Pepper theme">
  <br>
  <em>Salt &amp; Pepper Theme.</em>
</p>

<p align="center">
  <img src="docs/images/two-factor-classic-navy.png" width="100%" alt="Two-factor sign-in example in the Classic navy theme">
  <br>
  <em>Classic navy Theme.</em>
</p>

## What you can do

| Edit | Visualize |
| --- | --- |
| Write FSMs in the [Oxidate](https://github.com/JoseClaudioSJr/Oxidate)-inspired DSL with live parse errors and line/column feedback. | Explore a deterministic state graph with TB/LR layout, pan, zoom, and refined transition routing. |
| Add, rename, describe, recolor, reposition, and delete states from the graph; set initial state and entry/exit actions. | Resize the editor, graph, issues, simulator, and event-log panes. |

| Simulate | Save and personalize |
| --- | --- |
| Post events, step, run/pause, jump to any state, and inspect the event log. | Save named event cycles; built-in examples include routes covering every event transition. |
| Auto-play a repeating event cycle, or follow the first declared outgoing event when the queue is empty. | Autosave machines locally; import and export `.fsm` / `.json` files. |
| Try the built-in Login, Sign-up, Admin sign-in, Password reset, and Two-factor sign-in examples. | Choose Salt & Pepper, its paper-white counterpart, or the legacy navy theme; toggle TB/LR layout; zoom and pan the graph. |

| Local account | Profile & reset |
| --- | --- |
| Sign in with username or email, or create one local account; signed-in state persists until explicit sign-out. Sign-up collects username, email, password, optional profile picture, and optional team name + role. | Profile modal edits username, email, profile picture, team name + role, and password; passwords are scrypt-hashed and never shown. Pictures are local files copied under `%APPDATA%\PlayState\avatars\`; a 1:1 circular cropper produces a square PNG. |
| No password recovery. | **Reset data** deletes the local account and workspace after two confirmations and returns to first-run sign-up. No network calls. |

## Quick start

For a ready-to-install Windows x64 build, download [PlayState Setup v0.2.0](https://github.com/Omar-Khaled-57/PlayState/releases/tag/v0.2.0) (`PlayState-Setup-0.2.0-win-x64.exe`). The installer includes the .NET runtime and installs for the current user without requiring administrator access.

To build from source, install the .NET 10 SDK:

```powershell
dotnet build PlayState.slnx
dotnet test PlayState.slnx
dotnet run --project src/PlayState.App
```

The app opens maximized; first launch opens local sign-up, a returning account opens sign-in, and a signed-in account opens straight to the workspace. A sample `TrafficLight` machine is created automatically. Choose an account-flow example from the **Workspace** selector to explore a more involved machine; these examples demonstrate FSM behavior and do not perform real authentication.

## Built with

| Layer | Technology |
| --- | --- |
| Desktop app | WPF, .NET 10, C# |
| Core | `PlayState.Core` - parser, simulator, layout, storage, crypto |
| UI | `PlayState.App` - MVVM views and Canvas graph renderer |
| Tests | xUnit in `PlayState.Core.Tests` |
| Local storage | Atomically written JSON under `%APPDATA%\PlayState\`, one-generation `.bak`, crash `.tmp` recovery |
| Local account | Single-device sign-in gate; `account.json` + `avatars/`, scrypt-hashed password |
| Password hashing | scrypt (`N=131072`, `r=8`, `p=1`) via `BouncyCastle.Cryptography` |

## Project scope

- **Local account, not an authenticator:** a single-device, offline sign-in/sign-up gate protects your own PlayState workspace; scrypt-hashed passwords are implemented and tested. The built-in account-flow FSM examples are demonstrations only and implement no authentication, and PlayState ships no auth provider for your own apps.
- **No code generation yet:** the platform-neutral Core is designed for future target emitters.
- **No user-code execution:** guards, entry/exit actions, and transition actions are parsed and logged but not evaluated or executed. Timers are not in the DSL; eventless transitions are supported.
- **No sticker set:** Staterina is the planned Rina-type mascot; no mascot assets ship.
- **No network calls, telemetry, or cloud sync:** everything is stored locally under `%APPDATA%\PlayState\`.

## Documentation

Start at the [documentation index](docs/README.md).

| Guide | What it covers |
| --- | --- |
| [Product](docs/product.md) | Capabilities and non-goals |
| [Architecture](docs/architecture.md) | Project boundaries and data flow |
| [Development](docs/development.md) | Prerequisites, commands, and conventions |
| [Configuration](docs/configuration.md) | Local files and settings |
| [Simulation guide](docs/simulation-guide.md) | Controls, event processing, and walkthrough |
| [Testing](docs/testing.md) | Test coverage and verification |
| [Deployment](docs/deployment.md) | Build and packaging |
| [Visual identity](docs/visual-identity.md) | Palette and PlayState mark |

## License

[MIT](LICENSE)
