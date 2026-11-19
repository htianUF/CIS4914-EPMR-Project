# Gameplay Input FSM Specification

## 1. Purpose and scope

Specify the behavior of a **pair of finite state machines per sensor/lane** `(IFSR_i, L_i)` in a Unity game implemented in C#. This specification describes required behavior and integration contracts, **not** the existing project's class structure, scene hierarchy, update loop, or input transport.

The input FSM converts sampled FSR readings into stable press/release events. The lane FSM interprets these events for gameplay. Force analytics are handled independently under `analytics_sampling_spec.md`.

## 2. Terms

- **FSR**: force-sensitive resistor; readings are sensor outputs and are not necessarily calibrated force values.
- **Sensor index `i`**: identifies a specific physical FSR.
- **Lane index `i`**: identifies the corresponding logical gameplay lane. The mapping is supplied by the host application.
- **Sample**: a reading containing at least sensor identity, value, and timestamp.
- **Press**: transition from unpressed/open to pressed/closed.
- **Release**: transition from pressed/closed to unpressed/open.
- **Thresholds**: `pressThreshold = x` and `releaseThreshold = y`, with `y < x`.

## 3. Input FSR state machine (`IFSR_i`)

### States

- `Open`: FSR is not considered actively pressed.
- `Closed`: FSR is considered actively pressed.

### Transition rules

| Current state | Condition on new valid reading `p` | Next state | Event |
|---|---|---|---|
| `Open` | `p > x` | `Closed` | `Pressed(i, timestamp, p)` |
| `Open` | `p <= x` | `Open` | None |
| `Closed` | `p <= y` | `Open` | `Released(i, timestamp, p)` |
| `Closed` | `p > y` | `Closed` | None |

`y < x` provides hysteresis so fluctuations near one threshold do not produce repeated presses/releases. Equality behavior is intentional and must be tested. `x` is 0.6 and `y` is 0.3.

### Initialization

- Initial logical state is `Open`.
- Initialization must **not** emit a synthetic `Pressed` or `Released` event.
- If the sensor is already held when monitoring begins, the first reading above `x` counts as a press; callers should decide whether such a press is gameplay-eligible.

### Invalid readings and sensor loss

- Invalid, missing, or stale readings **must not** be interpreted as zero force or an ordinary release.
- The input layer must expose a sensor-unavailable/fault indication or equivalent recoverable status.
- The application must choose and document its recovery policy (e.g. pause judging, reset input after reconnection). This spec does not assume one.

## 4. Lane gameplay state machine (`L_i`)

### States

- `Up`: no active physical press for this lane.
- `Pressed`: an active physical press for this lane.

### Transitions

| Current state | Input event | Next state | Gameplay effect |
|---|---|---|---|
| `Up` | `Pressed(i, t, p)` | `Pressed` | Notify gameplay that a press began; offer event to note-judgment logic |
| `Pressed` | `Released(i, t, p)` | `Up` | Notify gameplay that a press ended; offer event to note/hold judgment logic |
| `Up` | `Released` | `Up` | Ignore or report inconsistent event |
| `Pressed` | `Pressed` | `Pressed` | Ignore or report duplicate event |

The lane FSM is **event-driven**. Sampling while the input remains closed does not require a `Pressed -> Pressed` transition. This FSM tracks physical actuation; it **does not assume** any particular note format, scoring algorithm, or hit window.

### Gameplay-specific requirements

- Press/release events must be delivered in timestamp order for each lane.
- Each stable crossing produces **exactly one** corresponding edge event.
- Lane mapping and note timing/judgment behavior are supplied by the existing game, not defined here.
- The game must be able to distinguish a real input press from whether that press successfully hit a note. Missed, extra, and off-beat presses still occur physically.
- If the game supports hold/long notes, it may consume press begin/end times; whether a hold is successful is determined by the game's own rules.
- If the game pauses or ends mid-press, gameplay handling of the outstanding press must be explicit. Do not silently fabricate a physical release.

## 5. Integration contract (conceptual, not a required API)

Provide the equivalent of:

```csharp
// Types and signatures are illustrative only.
SensorSample { int SensorId; double TimestampSeconds; double Reading; }
InputEdge { int SensorId; double TimestampSeconds; EdgeKind Kind; double Reading; }

// For every input sample:
// 1. Route it to IFSR_i.
// 2. IFSR_i emits zero or one input edge.
// 3. Route edges to the mapped L_i.
// 4. L_i notifies existing gameplay judgment logic.
```

An application may implement this with plain C# objects, Unity components, events, queues, or other patterns. **No specific Unity lifecycle method, serial protocol, threading model, class name, or existing game architecture is assumed.**

Timestamp ordering must be preserved if sensor reads and gameplay evaluation occur on different threads. Game-facing Unity API calls must execute in a thread-safe way consistent with Unity's main-thread requirements.

## 6. Configuration

- `x` and `y` are defined in DataManager as const. They are in lbs of force

## 7. State invariants

1. At most one active press per lane.
2. Every normal `Open -> Closed` transition emits one press edge.
3. Every normal `Closed -> Open` transition emits one release edge.
4. Readings inside the hysteresis band retain the previous state.
5. Sensor loss and game termination cancel outstanding holds without fabricating releases.

## 8. Tests / acceptance criteria

- Input `[0, x + ε, x + ε, y + ε, y, 0]` produces exactly **one press and one release**, in that order (for `ε > 0` small enough that `y + ε < x`).
- `p == x` while `Open` does not press; `p == y` while `Closed` does release.
- Oscillation entirely within `(y, x]` does not toggle an existing state.
- Duplicate or out-of-order input events do not create two simultaneous presses in one lane.
- Independently pressing two sensors produces independent lane states.
- A press that misses all notes still emits a physical press/release pair.
- A long-note interaction can receive both timestamps without relying on repeated press events.
- Missing samples or disconnection do not produce a false `Released` event.
- The game will not let the player pause during a song, so ignore that edge case.

## Session analytics

Every valid physical press edge increments totalNotesPressed, even without a matched note. Held readings and releases do not. See [dynamic_difficulty_spec.md](dynamic_difficulty_spec.md) for playlist-session aggregation and between-session difficulty. Lane speed is 4 for all chart difficulties.
