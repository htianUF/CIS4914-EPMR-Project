# Continuous FSR Sampling and Session Analytics — Implementation Specification

## 1. Purpose and scope

Implement **note-aware gameplay analytics** for a Unity game written in C#. The system distinguishes two successful note types:

- **ShortPress:** coordination/timing performance for a short game note that registers as hit.
- **LongPress:** strength/force performance for a long game note that registers as hit, using continuous timestamped FSR sampling during the associated hold.

Analytics is **not** an archive of every physical FSR press. A valid sensor press with no successfully matched game note must not silently create a `ShortPress` or `LongPress` record. The sensor input layer must nonetheless deliver continuous samples and physical press/release events so the gameplay layer can evaluate notes, and analytics can evaluate qualified long holds.

This specification defines behavior and integration contracts, **not** existing class names, scene hierarchies, Unity components, data transport, persistence strategy, scoring rules, or hit windows.

## 2. Concepts and ownership

Keep the following conceptually distinct, regardless of how the host game implements them:

1. **Sensor sample:** timestamped value from a particular FSR.
2. **Physical input event:** press/release edge determined by the FSR input FSM (including hysteresis).
3. **Gameplay judgment:** the game's authoritative determination that a particular note was hit (or missed), including its type, lane, timing, and any computed accuracy. **Analytics must not invent its own hit detection.**
4. **Analytics record:** `ShortPress` or `LongPress` representing a note accepted by gameplay.
5. **Session:** the entire playlist playthrough from Start to Finish Session.

The host game is responsible for supplying gameplay judgments, session lifecycle events, note type and identity, and mappings between sensors and lanes. Analytics consumes these contracts without assuming how they are produced.

## 3. Inputs / interface contracts

Implement a suitable integration boundary with the following **logical** data. These are contracts, not prescribed C# APIs.

| Input | Minimum information | Notes |
|---|---|---|
| FSR sample | sensor/lane identity, timestamp, reading, validity | Preserve timestamp order within each sensor and documented units. |
| Physical press edge | sensor/lane identity, timestamp, press occurrence identity or correlation handle | Timestamp should represent the **physical press onset** detected by the FSR FSM, not the Unity frame when analytics is notified. |
| Physical release edge | sensor/lane identity, timestamp, matching press handle | Enables proper long-press end handling. |
| Note hit judgment | note identity, note type (`Short`/`Long`), lane, originating physical press handle and timestamp, hit/accepted status | For short notes, include the game's accuracy value.. |
| Long-note lifecycle | note identity, qualification/start, hold termination, success/failure or cancellation status | A long note may have a start-hit judgment and separate completion judgment; host game defines which count as a hit. |
| Session lifecycle | session identity, user identity, session timestamp/time origin, end event | Preserve host session identity/key convention. |
| Session metadata | playlist ID, speed level, strength level, completion percentage, total notes, created-at | Values and calculations supplied by the host game. |
| Force target | target value, unit, configuration/context | Required for reproducible long-press sustained-force metrics; avoid silently changing it within a measurement. |

All event timestamps and sample timestamps used together must be converted to **one consistent timebase** (preferably monotonic, with a defined session origin). `start_time` is an elapsed session offset.

### Press-event vs judgment timing

A hit may be processed later than the physical input that caused it. **Do not stamp `ShortPress.start_time` with the processing time, the note's scheduled hit time, or the judgment callback time.** Use the physical press timestamp associated with the hit. This is the timestamp of the press **that registers the point as a hit**.

Ensure the note-hit event can be correlated to the correct physical press, especially where multiple sensors are active or judgments arrive asynchronously.

## 4. Data model

### `Session`

| Field | Meaning |
|---|---|
| `session_id` | Weak/locally unique key under user, per proposed schema. |
| `user_id` | User identifier / owner. |
| `playlist_id` | Associated playlist foreign key. |
| `datetime` | Session date/time per app convention. |
| `speed_level` | Speed setting for this session. |
| `strength_level` | Strength setting for this session. |
| `completion_percentage` | Host game's completion metric. |
| `created_at` | Record creation timestamp. |
| `total_notes` | Total notes spawned across all songs in a session. |

The diagram uses `(user_id, session_id)` as the identifying key for a session. `LongPress` and `ShortPress` each belong to exactly one session; a session can have zero or more of each.

### `ShortPress`

| Field | Meaning |
|---|---|
| `press_id` | Press record identifier within the chosen identifying-key scope. |
| `session_id`, `user_id` | Parent session identifiers. |
| `accuracy` | **Gameplay-provided** measure of closeness to the note hit zone. Document range, unit, sign, and whether greater/less is better. |
| `lane` | Game lane matched by the successfully hit short note. |
| `start_time` | Timestamp of **the physical press edge that registered this short-note hit**. |

Create **one** `ShortPress` record when a short note is authoritatively judged hit. Do not emit for unsuccessful attempts, idle sensor presses, or a note merely entering its hit window. If the host game supports multiple scoring stages, specify the single event representing a registered hit so duplicates cannot occur.

### `LongPress`

| Field | Meaning |
|---|---|
| `press_id` | Press record identifier within the chosen identifying-key scope. |
| `session_id`, `user_id` | Parent session identifiers. |
| `duration` | Measured long-note hold duration in seconds; see boundary definition below. |
| `max_force` | Highest valid force/sensor value in measurement interval. |
| `seconds_sustained_above_target_force` | Time continuously held at or above a fixed calibrated/configured target. See metric definition below. |
| `avg_force` | Time-weighted average over the measurement interval. |
| `song_id` | Database song identity for the current song. |
| `lane` | Game lane for the recognized long note. |
| `start_time` | Timestamp of the physical press that initiated the recognized long-note hold, **or** a later game-defined eligible hold start; policy must be explicitly chosen and documented. |

A long note requires note identity, physical press association, sample interval, and an authoritative success/eligibility decision. **Do not assume** merely staying physically pressed is equivalent to successfully hitting a long note.

### Additional logical metadata (if not already available elsewhere)

To interpret the analytics without guessing, retain or associate: `note_id` (deduplication/correlation), force units and calibration/version, fixed `target_force` used, end timestamp or end reason, and whether a hold was completed/interrupted. These can be internal metadata, other related records, or schema additions; this spec does **not** mandate new columns. If `ShortPress` and `LongPress` IDs share a namespace, define that rule; otherwise they may be unique per table under the parent session.

## 5. Sampling and event flow

### A. Session begins

- Receive the host game session ID/user ID, common timestamp origin, lane/sensor mapping, and settings.
- Initialize per-sensor sample handling and per-note analytics state without assuming any Unity scene-object architecture.
- Determine the long-note force target from explicit host configuration; document its unit and whether it varies by `strength_level`.

### B. Each sensor sample arrives

- Consume valid timestamped readings at the sensor's actual cadence; do **not** assume Unity `Update()` / `FixedUpdate()` represent sample timestamps.
- Forward input to the input-state/gameplay systems through the existing integration mechanisms.
- Collect force points for a **currently qualified/eligible long-note measurement**. If samples may precede delayed gameplay judgment, use a bounded per-sensor buffer or another correlation method so onset samples are not lost.
- Do not persist a `ShortPress` for each sample. Short-note analytics is event-driven.
- Physical presses outside successfully associated note events must not become either analytics record type.

### C. Short-note hit

1. Receive authoritative successful `Short` note judgment.
2. Resolve the physical press event responsible for the hit.
3. Create one `ShortPress` containing session/user, lane, accuracy, and `start_time = timestamp of that physical press edge`.
4. Reject or ignore duplicate judgments for the same hit, as appropriate for the host's event semantics.

### D. Long-note hit / hold

1. Receive the authoritative long-note **start/eligibility** event and associate the note with a physical press and lane.
2. Establish `start_time` and measurement interval boundaries according to an **explicit game-provided policy**. Default proposal: start at the physical press onset that triggered the accepted long note, then measure until its matching physical release or the host game's long-note end boundary, whichever is earlier. The game must confirm whether early release invalidates the note, partially awards credit, or still produces an eligible record.
3. Retain timestamped samples over the eligible interval (including buffered samples from onset if judgment arrives late).
4. When the host resolves the note, finalize metrics and emit **one** `LongPress` record **if the host considers it a hit for analytics purposes**. Otherwise discard or separately handle failed/partial attempts; do not mislabel them as successful records.
5. Prevent data from one hold or lane from leaking into another; multiple simultaneous long notes must be distinguishable by identity.

### E. Session ends / interruption

- Finish any completed records and handle unresolved long notes under explicit game-provided eligibility rules.
- A disconnect or session termination is **not** a fabricated physical release or successful note completion.
- Produce/store one `Session` record with the host-provided session fields; the storage mechanism and ordering are integration choices.

## 6. Long-note metric definitions

For a qualified hold interval `[t_start, t_end]`, with timestamped force signal `F(t)`:

- **Duration (seconds):** `t_end - t_start`, using explicitly defined measurement boundaries. If the gameplay note lasts longer than the user's hold, do not automatically attribute the full note length.
- **Maximum force:** `max(F_i)` of valid measurements within the interval.
- **Average force:** time-weighted average `∫ F(t) dt / duration`. Choose/document the interpolation rule (e.g., piecewise constant or trapezoidal); do not blindly average samples if intervals differ.
- **Seconds sustained above target force:** recommended definition is the **longest uninterrupted interval** with `F(t) >= fixed_target_force`. Do not confuse this with total cumulative time above target. If your desired metric is instead cumulative time, rename/document it accordingly; the current schema name alone does not disambiguate.
- Force points are processed incrementally and are not retained or uploaded.

Sensor ADC measurements and arbitrary pressure ratings are **not calibrated Newtons**. Until calibration is established, label stored values and targets as sensor readings rather than physical force. If comparing strength across sessions, retain the units, force target, calibration configuration, and `strength_level` context. A varying threshold across sessions changes the meaning of sustained-target time.

Handle timestamp equality, threshold equality, interpolation at target crossing, missing data, and release-edge sample inclusion consistently. A gap beyond configured tolerance must **break continuous sustained time** and be reported as missing coverage rather than treated as a sustained hold.

## 7. Correctness, concurrency, and robustness

- Handle overlapping input across multiple FSRs and simultaneous notes on different lanes.
- Do not conflate multiple physical press events with the same note or attach a note to the wrong press after delayed judgment.
- Associate timestamps across the sample stream, physical edge events, and note judgments reliably.
- Define deterministic behavior for repeated hit callbacks, reordered samples, duplicate samples, invalid readings, disconnects, scene transitions, and session termination.
- Avoid long-lived unbounded memory growth: long-note sample collections must end when the corresponding measurement ends; any pre-judgment buffer must be bounded.
- If sampling occurs on a background thread, synchronize data safely and interact with Unity APIs only from supported contexts.
- Let the existing application choose storage and serialization; do not prescribe MonoBehaviours, managers, singletons, database tables, or network protocols.

## 8. Acceptance tests

1. Short note hit at scheduled time `5.000 s` with qualifying physical press at `5.080 s` produces one `ShortPress` with `start_time = 5.080 s` and accuracy per the host game's judgment, not `5.000 s` or callback-delivery time.
2. Sensor press without a note hit produces **no** `ShortPress` or `LongPress` record.
3. Short note judged missed produces no `ShortPress` even if the sensor is physically pressed.
4. Repeated delivery of one short-note hit judgment does not produce multiple records.
5. Long note accepted with valid samples produces one `LongPress` whose `start_time`, `duration`, `max_force`, time-weighted `avg_force`,  and sustained-target metric match a synthetic expected trace.
6. Long-note judgment received after physical onset still includes the correct onset and initial samples (when required by the boundary policy).
7. An unsuccessful/aborted long-note attempt is not recorded as a successful `LongPress` unless game policy explicitly marks it eligible.
8. Simultaneous long notes on separate lanes yield independent force metrics and metrics.
9. Irregular sampling intervals yield correct time-weighted mean; a sub-target dip divides sustained-target intervals; a data gap beyond tolerance breaks continuity.
10. Session record includes playlist, speed level, strength level, total notes, completion percentage, and date/creation fields supplied by the host.
11. Session end or sensor disconnect mid-hold does not produce a false successful long-note record or fabricate a release.
12. Both press types correctly associate with their parent session and preserve lane and start-time conventions.

## 9. Explicit integration decisions (do not assume)

Before coding against the project, locate the game's existing definitions or request decisions for:

- How the game represents short vs long notes, judges hits/misses, and defines `accuracy`.
- When a long note qualifies as **hit**: at hold onset, after full completion, or with partial credit; whether failed long holds should be excluded or tracked separately.
- Long-note measurement `start_time` and end boundary (physical press onset, game hit-zone entry, scheduled tail, release, etc.), and whether the default proposed rule fits gameplay.
- Sensor transport/cadence, timestamp mapping, calibration and force units, target force and its relation to strength levels.
- Sensor-to-lane mapping; overlap/duplicate-note behavior; how input events correlate to note judgments.
- Missing-sample tolerance and interpolation/boundary policy.
- Which clock representation is stored for `start_time` and raw point timestamps.
- Where/how `all_force_points` and records are persisted, retention policies, key generation, and any schema constraints.
- Definition of session completion percentage and total-note counting.

**Out of scope:** restructuring the gameplay FSM, rewriting note hit detection, choosing an architectural pattern, and inventing scoring/calibration rules. The analytics implementation should adapt to the game rather than redesign it.

## Playlist-session revision

The current lifecycle, aggregate fields, nullable completion, incremental force metrics, and scoring contract are defined in [dynamic_difficulty_spec.md](dynamic_difficulty_spec.md), which supersedes conflicting per-attempt and raw-trace retention guidance above. Both press types carry song_id.
