# Product

## The idea

PlayState is a local state-management simulator for learning and demonstrating finite-state machines. It takes inspiration from [Oxidate](https://github.com/JoseClaudioSJr/Oxidate): a readable DSL, a live graph, and a debug simulator. It is not a fork and does not generate Rust code.

The audience is a student or demo presenter who needs a self-contained Windows app: no cloud account, no database, no deployment story.

## What it does today

| Capability | Where it lives |
| --- | --- |
| Open straight into the workspace | `src/PlayState.App/ViewModels/MainViewModel.cs` |
| Edit an FSM in DSL text and see live issues | `src/PlayState.App/Views/WorkspaceView.xaml`, `src/PlayState.Core/Parsing/FsmParser.cs` |
| Use a themed custom title bar with native window controls | `src/PlayState.App/MainWindow.xaml`, `src/PlayState.App/MainWindow.xaml.cs` |
| See states and transitions laid out on a canvas | `src/PlayState.App/Views/GraphView.xaml.cs`, `src/PlayState.Core/Layout/LayeredLayoutEngine.cs` |
| Add, edit, rename, delete, color, drag, and mark states initial from the graph | `src/PlayState.App/Views/GraphView.xaml.cs`, `src/PlayState.App/Views/StateEditorWindow.xaml.cs`, `src/PlayState.Core/Editing/FsmSourceEditor.cs` |
| Jump the simulation to any state from the graph or the simulator selector | `src/PlayState.Core/Simulation/FsmSimulator.cs`, `src/PlayState.App/ViewModels/SimulatorViewModel.cs` |
| Resize the DSL, graph, issues, and simulator panes with splitters | `src/PlayState.App/Views/WorkspaceView.xaml`, `src/PlayState.App/App.xaml` |
| Post events, step, run, auto-cycle, and read a log | `src/PlayState.App/ViewModels/SimulatorViewModel.cs`, `src/PlayState.Core/Simulation/FsmSimulator.cs` |
| Save named event cycles; built-in examples are seeded with routes covering every event transition, including loop-closing transitions | `src/PlayState.Core/Storage/WorkspaceState.cs`, `src/PlayState.Core/Models/FsmDocument.cs` |
| Run follows outgoing transitions and animates the active connector; state cards keep their chosen colors and positions | `src/PlayState.App/Views/GraphView.xaml.cs`, `src/PlayState.Core/Models/FsmDocument.cs` |
| Save machines locally and move them in/out as `.fsm` / `.json` | `src/PlayState.Core/Storage/`, `src/PlayState.App/ViewModels/WorkspaceViewModel.cs` |
| Browse built-in Login, Sign-up, Admin sign-in, Password reset, and Two-factor sign-in FSM examples in the Workspace machine selector | `src/PlayState.Core/Examples/FsmExampleLibrary.cs`, `src/PlayState.App/ViewModels/WorkspaceViewModel.cs` |
| Switch between Salt & Pepper, its paper-light counterpart, and the legacy navy theme; toggle TB/LR layout | `src/PlayState.App/Themes/`, `src/PlayState.App/Infrastructure/ThemeManager.cs` |

## DSL scope

Supported statements:

```text
fsm TrafficLight {
  [*] --> Red
  state Red: "Stop signal" {
    entry / turn_on_red()
    exit / turn_off_red()
  }
  state Yellow
  state Green
  Red --> Green : timer_expired / log()
  Yellow --> Red : timer_expired [can_reset]
}
```

Guards and action text are parsed, displayed, and logged. They are **not evaluated or executed** in v1.
The built-in account-flow examples are FSM demonstrations only; they do not implement authentication.

## Non-goals and known gaps

- No stickers in v1. Staterina is the planned Rina-type mascot, but no `rina/` asset folder ships yet.
- No sign-in UI yet. The auth view models and scrypt storage are retained and tested, but the gate is the final increment.
- No code generation or target picker. The Core model is platform-neutral so emitters can be added later one target at a time.
- No timers, choice points, or hierarchical states.
- No user-code execution from actions.
- No password recovery. The explicit **Reset data** action deletes any stored local account and workspace after two confirmations, then rebuilds the starter workspace. If a deletion fails, it reports the exact paths and keeps the remaining files.
- No network calls, telemetry, or cloud sync.

## Future direction

A future increment adds a tech picker (C# first, then Flutter/Dart, Kotlin, Java) with one emitter per target and compile-level tests. Each target is its own TDAIM increment under the audit protocol.
