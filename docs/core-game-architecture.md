# Core game architecture

## Purpose and scope

The game adapts rhythm gameplay to repeated finger and pinch exercises, with analytics that let users and specialists track progress across song runs. This document defines the high-level responsibilities of `GameManager`, `DataManager`, `GameplaySession`, and `SongScanning` and how they collaborate.

The responsibilities below describe the intended architecture. The final section identifies differences in the current implementation. Backend synchronization and durable storage are planned capabilities, not existing behavior.

## Ownership overview

- **GameManager:** coordinates the live Unity game, game objects, audio, and FSR input acquisition.
- **DataManager:** owns user configuration, access to song data, and retention of analytics across runs; eventually owns durable persistence and backend synchronization.
- **GameplaySession:** owns the gameplay rules, input interpretation, and analytics for one song attempt.
- **SongScanning:** transforms supplied playlist and chart data into song selection models and a playable note queue, independently of where that data is stored.

A **song run** is one attempt at one song and has one `GameplaySession`. A broader **play session** can contain several song runs, including repeated attempts at the same song. `DataManager` retains their results across scene changes.

## GameManager

`GameManager` is the coordinator at the Unity runtime boundary. It connects the selected song, the scene, the physical device, and the active `GameplaySession`.

Its responsibilities are to:

- Start and stop a song run, create its `GameplaySession`, and coordinate scene transitions and results presentation.
- Coordinate game objects through components such as `NoteSpawner`, including note visuals, strength meters, and score displays.
- Schedule audio and note playback against a shared timing origin and translate input timestamps into the session's timebase.
- Open, read, and close the FSR connection; timestamp and queue readings; forward lane readings and input availability to `GameplaySession`. Keyboard fallback also enters through this boundary.
- Forward gameplay events to visual feedback and update displayed outcome counts.
- End completed or interrupted runs and hand finalized analytics to `DataManager` once per run.

Reading the device belongs here; deciding whether a reading constitutes a press or a successful note belongs to `GameplaySession`. Unity APIs and scene-object updates remain on the main thread, even when device acquisition uses a background thread.

`GameManager` should receive prepared song data and configuration. It should not parse charts, fetch user settings, calculate force summaries, or implement persistence and network requests.

## DataManager

`DataManager` is the application's data boundary. Its lifetime spans song runs and scene changes, allowing the game to retain progress while the user selects and plays additional songs.

Its responsibilities are to:

- Supply user and playlist context and difficulty configuration, including speed and strength settings needed by preparation and gameplay.
- Obtain playlist metadata, chart contents, and audio resources through data-source adapters. Local files, a database, or a backend are implementation details behind this boundary.
- Retain finalized song-run analytics and their user, playlist, and configuration context across runs.
- Own the lifecycle of retained results, including beginning a new play session and determining when results may be cleared.
- Eventually persist analytics durably and synchronize with the backend: fetch user difficulty settings and submit analytics to the appropriate endpoint.

Backend synchronization should operate on finalized data without requiring an active game scene. Saving, upload status, and retry handling belong to this boundary rather than the frame-by-frame gameplay loop. Starting a new play session must not silently discard results still awaiting required persistence or synchronization.

`DataManager` supplies a consistent configuration snapshot for each run. Later settings refreshes should apply to subsequent runs so that recorded analytics remain interpretable against the settings actually used.

It does not judge notes, interpret live FSR readings, instantiate gameplay objects, or calculate the per-run analytics it stores. Source retrieval may be delegated to adapters; chart interpretation belongs to `SongScanning`.

## GameplaySession

`GameplaySession` is the plain C# engine for one song attempt. It receives prepared note definitions, run metadata and configuration, timestamped lane readings, and explicit time advancement from `GameManager`.

Its responsibilities are to:

- Maintain each lane's input state, including press/release transitions and unavailable input.
- Coordinate authoritative note judgments through `NoteJudge`, including hits, misses, and note-to-physical-press association.
- Manage accepted long-note measurements and their completion or cancellation.
- Produce the song-run summary, short-press records, long-press records, and retained force traces; calculate force metrics for eligible holds.
- Emit judgment, input-edge, and force-sample events for `GameManager` to present.
- Finalize completed or interrupted runs according to gameplay policy, without inventing successful holds or physical releases when input becomes unavailable.

`GameplaySession` owns the meaning of gameplay and analytics events. `GameManager` owns their presentation, and `DataManager` owns retention and delivery of their results.

The session does not access serial ports, Unity objects, scenes, audio playback, files, databases, or HTTP endpoints. Keeping those dependencies outside it allows gameplay rules and analytics calculations to be exercised independently of the Unity scene and hardware.

## SongScanning

Despite its current name, the intended role of `SongScanning` is song preparation: converting supplied user-specific playlist and chart data into representations the game can use.

Its responsibilities are to:

- Accept playlist entries, song metadata, chart contents, and the selected difficulty from the data boundary.
- Prepare song selection models containing display information and the identity needed to select a song.
- Parse and validate the selected chart, select the appropriate difficulty section, and convert chart timing into playable note times.
- Produce an ordered note queue containing lane, start time, and duration, preserving simultaneous notes and distinguishing short and long notes.
- Report preparation failures to the caller so an invalid song does not start gameplay.

The output queue contains **note data**, not already spawned Unity note objects. `NoteSpawner`, coordinated by `GameManager`, creates the live objects at playback time.

For song buttons, `SongScanning` supplies the selection models that a UI component such as `ButtonSpawner` binds to button prefabs. Button instantiation and click handling remain presentation responsibilities. This keeps chart conversion usable without a particular scene or UI layout.

`SongScanning` must not discover disk folders, query databases, fetch backend data, or depend on file paths and `FileInfo` objects. A chart supplied from disk and the same chart supplied by a server should produce the same prepared notes. Audio retrieval and decoding also belong outside chart conversion; prepared song information can reference audio supplied by the data boundary.

## Collaboration and lifecycle

1. **Load user context:** `DataManager` obtains the user's configuration, playlist, and song resources through the available data source.
2. **Prepare selection:** `SongScanning` converts supplied playlist data into selection models. The selection UI creates buttons from those models.
3. **Prepare a song:** after selection, `SongScanning` converts the supplied chart and selected difficulty into a note queue. The caller proceeds once the chart and audio are ready.
4. **Start a run:** `GameManager` receives the prepared song and configuration, creates a fresh `GameplaySession`, and coordinates audio and note spawning.
5. **Process gameplay:** `GameManager` forwards timestamped FSR readings and time advancement. `GameplaySession` interprets input, judges notes, and accumulates analytics. Its events drive visual feedback through `GameManager`.
6. **Finalize and retain:** `GameManager` ends the run and hands its finalized results to `DataManager`. A subsequent song receives a new `GameplaySession`; earlier results remain retained.
7. **Persist and synchronize:** when implemented, `DataManager` saves and submits results according to the application's persistence policy, independently of gameplay presentation.

## Current implementation and alignment work

The current code already provides several of these boundaries, but some responsibilities still cross them:

- [`GameManager`](../Assets/Scripts/GameManager.cs) coordinates input, audio, spawning, and results. It also prints analytics on Finish Session; serialization and delivery should move behind `DataManager` as persistence is added.
- [`DataManager`](../Assets/Scripts/DataManager.cs) survives scene changes and retains finalized `GameplaySession` objects in a static list. Configuration and identifiers are local/mock values. Retention is in memory only: there is no durable save or backend synchronization. Starting a new play session currently clears the list.
- [`GameplaySession`](../Assets/Scripts/Gameplay/GameplaySession.cs) already implements input interpretation, gameplay coordination, and analytics in an assembly with no Unity engine references. Finalized result records should become the storage handoff so future persistence does not depend on retaining the entire gameplay engine.
- [`SongScanning`](../Assets/Scripts/SongScanning.cs) currently discovers local setlist folders, reads song metadata, exposes file references, and coordinates loading the song selector scene. These source and navigation responsibilities sit outside its intended transformation role.
- [`ButtonSpawner`](../Assets/Scripts/ButtonSpawner.cs) currently creates selection buttons, reads and parses charts, builds the note queue, loads audio, and enters the game scene. Chart conversion should move into `SongScanning`; source retrieval should sit behind the data boundary, while button creation remains in the UI.

These are responsibility boundaries for future changes, not a requirement to implement backend integration or refactor the runtime as part of this document.
