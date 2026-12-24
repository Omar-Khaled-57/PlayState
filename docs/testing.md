# Testing

## Automated suite

Command from the project root:

```bash
dotnet test PlayState.slnx --no-build --no-restore
```

Measured result on this machine: **106 passed, 0 failed, 0 skipped**.

| File | Covers |
| --- | --- |
| `tests/PlayState.Core.Tests/ParserTests.cs` | Valid DSL, curly-quoted descriptions, brackets in actions, multiple guards, empty guards, content before header, comments before header, missing initial state, unknown target, duplicate state and token columns, missing machine brace, trailing content, unrecognised statement with line number |
| `tests/PlayState.Core.Tests/SimulatorTests.cs` | Reset, matching transition, transition/entry/exit action logs (recorded only), empty queue, ignored event, ε transition, terminal-state detection, self-loop, guard recorded but not evaluated, bounded log, jump to a declared state, rejection of unknown jump targets |
| `tests/PlayState.Core.Tests/FsmSourceEditorTests.cs` | Add, update/rename, compact `Target:event` rename, delete, initial-state promotion, transition cleanup, last-state protection, invalid names, curly-quoted descriptions, comment and indentation preservation |
| `tests/PlayState.Core.Tests/ScryptHasherTests.cs` | RFC 7914 vector, hash/verify round trip, wrong password, malformed hash, excessive cost parameters |
| `tests/PlayState.Core.Tests/JsonFileStoreTests.cs` | Atomic write, failed-write temp cleanup, one-generation backup, crash-temp recovery, recovery write that preserves the good backup, missing file, corrupt file, unsupported schema, null machine element, manual state-position round trip, normalization of older documents |
| `tests/PlayState.Core.Tests/StatePositionTests.cs` | Manual drag position transposition between top-to-bottom and left-to-right layouts |
| `tests/PlayState.Core.Tests/LocalAuthServiceTests.cs` | First-run account, login rejection, duplicate account refusal |
| `tests/PlayState.Core.Tests/LocalAccountProfileTests.cs` | Email/pfp/team profile fields, schema v1->v2 load, persisted signed-in session + sign-out (no backup resurrection), username-or-email login, profile update, password change, profile-picture import/replace/clear + type rules, email validation |
| `tests/PlayState.Core.Tests/FsmExampleLibraryTests.cs` | Built-in workflow examples parse, and workspace seeding is persisted once without replacing user machines |
| `tests/PlayState.Core.Tests/StateFlowWalkthroughTests.cs` | Annotated Core lifecycle: DSL parse → editor `AddState` → re-parse → simulate → rebind without discarding session → atomic persist and reload |

## Measured quality gates

| Gate | Result |
| --- | --- |
| Debug build | 0 warnings, 0 errors |
| xUnit | 106 passed |
| `dotnet list PlayState.slnx package --vulnerable --include-transitive` | No vulnerable packages in any project |
| Source secret scan (case-insensitive grep for key/secret/token/password literals) | No credentials found |
| Desktop runtime smoke | `PlayState.App.exe` launched and stayed running for 4 seconds, then was stopped cleanly |
| Custom title bar smoke | Launch succeeds with `WindowChrome` active. UIA names, caption drag, double-click maximize/restore, and right-click system menu verified with synthetic input. |
| State editor smoke | UIA created a state through the GUI dialog and confirmed the generated DSL plus the simulator jump selector. |
| Contrast | Text pairs pass WCAG AA; light-mode control borders exceed 3:1 against input and surface fills |

### Contrast measurements

Computed from the actual theme brush values with the WCAG relative-luminance formula.

| Mode | Pair | Ratio | Requirement |
| --- | --- | ---: | --- |
| Salt & Pepper | text / surface | 14.32:1 | 4.5:1 |
| Salt & Pepper | muted / surface | 10.29:1 | 4.5:1 |
| Salt & Pepper | accent / surface | 8.55:1 | 4.5:1 |
| Salt & Pepper | accent text / accent | 7.77:1 | 4.5:1 |
| Salt & Pepper | error / surface | 5.75:1 | 4.5:1 |
| Salt & Pepper | edge / surface | 4.59:1 | 3:1 UI component |
| Salt & Pepper | simulator header accent | 7.09:1 | 4.5:1 |
| Salt & Pepper | title text / bar | 14.32:1 | 4.5:1 |
| Salt & Pepper | title muted / bar | 10.29:1 | 4.5:1 |
| Salt & Pepper | title text / hover | 11.04:1 | 4.5:1 |
| Salt & Pepper | close glyph / hover | 6.47:1 | 4.5:1 |
| Salt & Pepper Light | text / surface | 17.94:1 | 4.5:1 |
| Salt & Pepper Light | muted / surface | 14.58:1 | 4.5:1 |
| Salt & Pepper Light | accent / surface | 7.21:1 | 4.5:1 |
| Salt & Pepper Light | accent text / accent | 7.21:1 | 4.5:1 |
| Salt & Pepper Light | error / surface | 7.52:1 | 4.5:1 |
| Salt & Pepper Light | edge / surface | 7.48:1 | 3:1 UI component |
| Salt & Pepper Light | control border / input fill | 4.19:1 | 3:1 UI component |
| Salt & Pepper Light | simulator header accent | 5.35:1 | 4.5:1 |
| Salt & Pepper Light | title text / bar | 17.94:1 | 4.5:1 |
| Salt & Pepper Light | title muted / bar | 14.58:1 | 4.5:1 |
| Salt & Pepper Light | title text / hover | 13.18:1 | 4.5:1 |
| Salt & Pepper Light | close glyph / hover | 6.47:1 | 4.5:1 |
| Classic navy | text / surface | 15.79:1 | 4.5:1 |
| Classic navy | muted / surface | 13.40:1 | 4.5:1 |
| Classic navy | accent / surface | 8.87:1 | 4.5:1 |
| Classic navy | accent text / accent | 7.77:1 | 4.5:1 |
| Classic navy | error / surface | 8.70:1 | 4.5:1 |
| Classic navy | edge / surface | 6.44:1 | 3:1 UI component |
| Classic navy | simulator header accent | 6.89:1 | 4.5:1 |
| Classic navy | title text / bar | 15.79:1 | 4.5:1 |
| Classic navy | title muted / bar | 13.40:1 | 4.5:1 |
| Classic navy | title text / hover | 11.24:1 | 4.5:1 |
| Classic navy | close glyph / hover | 6.47:1 | 4.5:1 |

## Not applicable / not configured

- **Lighthouse:** N/A — WPF desktop app, not web.
- **Network throttling:** N/A — no network calls.
- **Gitleaks / trufflehog:** not configured; the source grep above was used instead and is recorded here as the available gate.
- **Automated UI tests:** none in the test project. Runtime UIA/synthetic-input smoke checks covered workspace controls, warning banners, autosave flush, failed close-time save cancellation and retry, valid/invalid import, export, corrupt-JSON recovery, graph drag pan and focus indicator, the create-state dialog, graph state drag persistence and keyboard state actions (Tab/Enter/Ctrl+arrow), auto-layout clearing, theme switching through the selector, the simulator jump selector, simulator action logs, auto-event checkbox lifecycle, slider keyboard adjustment, empty-workspace editor state, reset cleanup of `account.json.tmp` and `account.bak`, and title-bar drag/double-click/right-click.
- **Graph state gestures:** synthetic mouse input verified dragging and per-machine position persistence, and UIA verified the **Auto layout** button clears those positions. Double-click edit and the right-click menu remain manual checks.
- **Resizable panes:** the DSL/graph, graph/simulator, simulator/log, and editor/issues splitters are UI-only. They are verified by rebuild plus a manual drag pass in each theme; no automated layout test exists.
- **Animation profiling:** no automated FPS capture is configured. The Canvas renderer redraws on definition, layout, theme, active-state, and issue-count changes; dragging a state updates the card directly and redraws only the connector layer until drop.

## Regression rule

A fix on parser, simulator, storage, or crypto paths must get an xUnit regression test. UI-only fixes are verified by rebuild, smoke launch, and the relevant contrast/measurement gate.
