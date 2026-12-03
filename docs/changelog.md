# Changelog

## v0.1.1 - 2026-12-03

- Added a self-contained Windows x64 Inno Setup installer with per-user installation and optional desktop shortcut.
- The installer bundles the .NET runtime and preserves `%APPDATA%\PlayState\` user data on uninstall.

## v0.1.0 - 2026-12-03

First public release of PlayState, a local WPF finite-state-machine editor and simulator for Windows.

- Design FSMs in the DSL, inspect them as an interactive graph, and edit states visually.
- Simulate event flows with step/run controls, auto cycles, named saved cycles, and five built-in workflow examples.
- Save work locally and import/export `.fsm` and `.json` files.
- Includes Salt & Pepper, Salt & Pepper Light, and Classic navy themes.
- Requires the .NET 10 Windows Desktop Runtime. This release has no installer.

## Initial development build

- Scaffolded `PlayState.slnx` with `PlayState.Core`, `PlayState.App`, and `PlayState.Core.Tests`.
- Added [Oxidate](https://github.com/JoseClaudioSJr/Oxidate)-inspired DSL parsing with live issues.
- Added deterministic layered graph layout and WPF Canvas rendering with pan/zoom.
- Added event simulator with post/step/run/auto controls and a log.
- Added local JSON workspace with atomic writes, backup, and `.fsm` / `.json` import/export.
- Added Core scrypt password storage and auth flow, with the sign-in UI intentionally deferred.
- Added the original dark and light theme pair with measured WCAG AA contrast.
- Added generated multi-resolution PlayState icon.

## Shell polish increment

- Opened the app straight into the workspace; sign-in returns in the final increment.
- Replaced the native caption with a themed custom title bar using `WindowChrome`, including minimize, maximize/restore, close, drag, double-click toggle, and system menu.
- Removed the dead sign-out control and made **Reset data** reload a clean workspace without a stale autosave.
- Measured new title-bar contrast pairs; all pass WCAG AA.

See [`README.md`](../README.md) for the current feature inventory and [`testing.md`](./testing.md) for verified results.

## Layout and connector polish

- Added resizable splitters between the DSL editor and graph, the graph and simulator, and the simulator controls and log; the Issues list under the editor is resizable too.
- Reworked transition connectors: adjacent same-rank states link straight across the gap, blocked or stacked pairs arc around the rank, backward edges keep their outer lane, and forward edges use centered S-curves with flush arrowheads.
- Transition labels now dodge state cards and one another instead of stacking at a fixed offset.
- Refined the light theme: cleaner paper-white surfaces, calmer borders, a deeper teal accent, and re-measured WCAG AA contrast pairs.

## Workflow examples and accessibility

- Added Login, Sign-up, Admin sign-in, Password reset, and Two-factor sign-in FSM examples to the **Workspace** machine selector.
- Seeded examples are added once and never recreate deleted or overwrite existing machines.
- Seeded each built-in example with saved event routes covering all distinct simple paths and each event transition that closes a loop; route seeding is persisted so deleted routes stay deleted.
- Darkened light-theme text and teal accents, and re-measured contrast against the main surfaces and simulator.

## Salt & Pepper and state editing

- Ported the neutral charcoal **Salt & Pepper** palette from `dev/` and made it the default theme, with the paper-white variant labelled **Salt & Pepper Light**; the original navy theme remains as **Classic navy**.
- Added graphical state editing: create, rename, edit descriptions and entry/exit actions, change color, mark the initial state, and delete with transition cleanup. Generated DSL preserves surrounding comments and formatting.
- Made graph state cards draggable with positions persisted per machine, plus double-click edit, right-click options, and canvas actions for adding a state or re-running auto layout.
- Added a **Jump to** state selector to the simulator and click-to-jump on graph cards, with the jump recorded in the simulation log.
- Added Core regression tests for DSL state mutations, runtime state jumps, and position persistence; re-measured Salt & Pepper contrast pairs against WCAG AA.

## Hardening and accessibility pass

- Auto-event playback no longer builds a queue while Run is paused; queued events drain before Auto posts again.
- Manual graph positions now transpose with TB/LR layout changes, and state cards support Tab focus, Enter for options, Space to jump, and Ctrl+arrow movement.
- New machines use a unique name that matches their DSL header, and graph glows target the exact transition when guards or actions distinguish parallel edges.
- Dragging a state redraws only the connector layer until drop, keeping state cards and keyboard focus stable.
- The parser now accepts the same curly-quoted state descriptions as the graphical editor and rejects empty guards with a clear issue.
- Clearing the log clears the transition glow, machine switches reset run status, and failed atomic writes remove their temporary file while crash-left temporary files join the recovery chain.

## Verification fixes

- Renaming a state now also rewrites compact `Target:event` transition targets, so a valid machine cannot become unparsable after a rename.
- Wheel and keyboard zoom now stay anchored to the viewport centre after panning, and the zoom level is persisted in `workspace.json`.
- Auto mode no longer queues an event while Run is paused; it waits for playback and then posts on the next period.
- Editing a state preserves a custom colour that is not in the built-in palette instead of silently resetting it to the theme accent.
- A failed **Reset data** leaves the simulator and its pending autosave running, and the simulator is stopped only once the reset can complete.
- Single-click jump is deferred for the system double-click interval, so double-clicking a state to edit it no longer moves the simulation first.
- Losing focus from the active state restores its active border, and imported machine names are sanitised for export file names.
- Deepened the Salt & Pepper Light accent so the simulator header state name passes WCAG AA at 4.71:1; refreshed the measured contrast tables and palette documentation.
