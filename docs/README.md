# PlayState documentation

PlayState is a native Windows FSM simulator: write a machine in a Mermaid-like DSL, see it as a graph, and drive it with events. Everything is stored locally as JSON. The scrypt auth core backs a local sign-in/sign-up gate; signed-in state persists until explicit sign-out or **Reset data**.

Current version: **0.2.2**.

## Start here

1. [Product](./product.md) — what the app does and what it deliberately does not do.
2. [Architecture](./architecture.md) — project boundaries and data flow.
3. [State management](./state-management.md) — state ownership, data flows, and invariants.
4. [Development](./development.md) — verified commands and conventions.
5. [Testing](./testing.md) — what is actually covered and the measured results.
6. [Simulation guide](./simulation-guide.md) — how to step, run, and inspect a machine.

## Index

| Document | Purpose |
| --- | --- |
| [Product](./product.md) | Product story, feature inventory, non-goals |
| [Architecture](./architecture.md) | Stack, entry points, modules, storage boundaries |
| [State management](./state-management.md) | Ownership map, state flows, persistence rules, invariants |
| [Development](./development.md) | Prerequisites, commands, structure, conventions |
| [Configuration](./configuration.md) | Local files, settings, security notes |
| [Testing](./testing.md) | Test suites, commands, measured gates |
| [Simulation guide](./simulation-guide.md) | Simulator controls, event processing, and example walkthrough |
| [Deployment](./deployment.md) | Build artifacts and packaging state |
| [Changelog](./changelog.md) | Release history pointer |
| [Visual identity](./visual-identity.md) | Palette, PlayState mark, Staterina mascot direction |

## Canonical sources of truth

| Subject | File |
| --- | --- |
| Dependencies and commands | [`../PlayState.slnx`](../PlayState.slnx), `../src/*/*.csproj` |
| DSL grammar behaviour | [`../src/PlayState.Core/Parsing/FsmParser.cs`](../src/PlayState.Core/Parsing/FsmParser.cs) |
| Simulator behaviour | [`../src/PlayState.Core/Simulation/FsmSimulator.cs`](../src/PlayState.Core/Simulation/FsmSimulator.cs) |
| Persisted shapes | [`../src/PlayState.Core/Storage/`](../src/PlayState.Core/Storage/) |
| Theme colors | [`../src/PlayState.App/Themes/`](../src/PlayState.App/Themes/) |
| Icon generation | [`../tools/build-icon.ps1`](../tools/build-icon.ps1) |
