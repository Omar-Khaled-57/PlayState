# Using the simulator

The simulator lets you move through a finite-state machine one event at a time, play it automatically, and inspect every result in the event log. It models the machine only: it does not send emails, authenticate users, run guards, or execute actions.

## What the simulator shows

- **Current state** is the state the machine is in now. Reset starts at the DSL's initial state.
- **Steps** counts transitions, not events that were ignored.
- **Queued** counts posted events waiting to be processed.
- **Run status** explains whether the simulator is ready, running, waiting for events, or at a terminal state.
- The graph highlights the current state and briefly highlights the connector after a transition.

![Password-reset example as a state graph](./images/password-reset-graph.png)

## Step through the PasswordReset example

1. Select **PasswordReset** from the Workspace selector.
2. Click **Reset** to start at `ResetRequest` with an empty queue and log.
3. Type `submit_request` in the **Event** field and choose a matching suggestion, or click **All** to browse every event in the machine. Suggestions show whether the event has a transition from the current state and, when possible, the resulting state. Impossible events remain selectable because they may be valid from another state. Press **Enter** to choose a suggestion or post the typed event. Click **Post** to queue it; the current state does not change yet.
4. Click **Step** once. The queued event is consumed and the simulator moves to `SendingLink`.
5. Continue by posting the event for the branch you want, then clicking **Step**:

   | Current state | Event to post | Next state |
   | --- | --- | --- |
   | `SendingLink` | `request_accepted` | `CheckInbox` |
   | `CheckInbox` | `open_reset_link` | `VerifyToken` |
   | `VerifyToken` | `token_valid` | `NewPassword` |
   | `NewPassword` | `password_saved` | `ResetComplete` |

   Other branches include `request_failed` from `SendingLink`, `token_expired` from `VerifyToken`, and `password_rejected` from `NewPassword`.

The **Jump to** selector can move directly to any declared state for inspection. A jump clears queued events. **Reset** returns to the initial state, clears the queue and log, and sets Steps back to zero. **Clear log** only clears the log; it leaves the current state and queue alone.

![Simulator controls and event log](./images/simulator-controls.png)

## Run and automatic events

- **Run** processes transitions on a timer. If events are queued, it consumes them first. With an empty queue, it takes an available eventless transition; otherwise it follows the first declared outgoing event. **Pause** stops playback.
- **Run speed** controls the delay between Run steps.
- **Auto events** sends events from the **Cycle** field in order and repeats the list. Enter event names separated by commas; suggestions filter the event after the last comma, show whether it can follow the entered cycle prefix, and display the resulting state when possible. Choosing one adds it to the cycle. Click **All** to browse the complete event list. Enable Auto events, then click **Run**. Editing the cycle restarts the auto cycle from its first event; clearing it turns Auto off. **Period** controls how often the next cycle event is posted.
- **Saved cycles** switches the cycle editor to the saved-cycle picker; **Edit cycle** returns to text entry. Choose a saved cycle to load it into the editor. **Save** names the current cycle for the selected machine in either mode, and **Delete** removes the selected saved cycle after confirmation. Choosing a saved cycle loads it; editing the text afterward clears the saved-cycle selection.
- Valid machines without saved cycles receive a generated **Default flow** on load, including built-in examples and existing workspace machines.
- The five built-in examples also receive named saved routes covering every distinct event path that does not revisit a state, plus a final event for every transition that returns to an earlier state. This includes retry, resend, cancel, and sign-out transitions. Because loops can repeat indefinitely, arbitrary numbers of loop repetitions are not generated. Routes are seeded once; deleting one does not restore it.
- The simulator does not build an unlimited queue while paused. Auto waits for Run and for any queued event to be consumed.
- Run and Auto stop when the machine reaches a state with no outgoing transition.

## Read the event log

The log records queued events, successful transitions, ignored events, and declared guard/action text. If a posted event has no matching transition, the simulator follows an available eventless transition; if none exists, the event is consumed, logged as ignored, and the state does not change. Check the connector labels in the graph and post an event that leaves the current state.

Guards and transition/entry/exit actions are displayed in the log for inspection, but PlayState does not evaluate or execute them.
