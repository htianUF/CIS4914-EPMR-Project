# Core game architecture

The Unity game turns four-lane rhythm gameplay into finger and pinch exercises. Supabase provides authentication, active playlists, song assets, and persistent session analytics shared with the web dashboard.

A **song run** is one song attempt with its own `GameplaySession`. A **play session** spans Start through Finish Session and combines the song runs into one uploaded database session.

## Runtime responsibilities

- [`MainMenu`](../Assets/Scripts/MainMenu.cs) handles sign-in and starts a play session, clearing retained runs and generating a session UUID and UTC start time.
- [`DataManager`](../Assets/Scripts/DataManager.cs) persists across scenes. It owns the Supabase client, user difficulty settings, active-playlist downloads, retained runs, and analytics uploads. Authenticated downloads from the private `songs` bucket are written to temporary directories.
- [`SongScanning`](../Assets/Scripts/SongScanning.cs) coordinates playlist loading through `DataManager`, exposes song selection models with downloaded file references, and enters SongSelector. Failed loads offer Retry. Older local-setlist scanning helpers remain but are not used by this flow.
- [`ButtonSpawner`](../Assets/Scripts/ButtonSpawner.cs) creates song buttons, parses the selected chart, builds the note queue, decodes Ogg audio, and enters Game. Songs already attempted in the current play session are disabled in the selector.
- [`GameManager`](../Assets/Scripts/GameManager.cs) coordinates audio, input acquisition, note spawning, gameplay events, results, and run finalization. `NoteSpawner`, note components, and strength meters present the game state.
- [`GameplaySession`](../Assets/Scripts/Gameplay/GameplaySession.cs) is the plain C# engine for one run. It interprets lane readings, delegates judgments to `NoteJudge`, records analytics, and emits events for presentation. It has no Unity, serial, filesystem, or network dependencies.

## Song preparation and timing

`ButtonSpawner` selects the first available chart section from MediumSingle, HardSingle, and ExpertSingle. It keeps lanes 0–3 and only the first playable note at each tick. Easy and Medium reduce note density; Hard retains the resulting notes. Holds are capped at the next retained note's start.

`ChartTiming` converts chart ticks using resolution and BPM changes. `GameManager` and `NoteSpawner` share a scheduled audio DSP origin so audio, note visuals, and judgments use aligned timing. Input timestamps are translated into the run's timebase.

Speed levels 0–3 select Easy, 4–6 Medium, and 7–9 Hard. Lane movement speed is currently fixed at 4; strength level supplies the hold-force target.

## Hardware and keyboard input

The [Arduino sketch](../hardware/fsr-multiple/fsr-multiple.ino) reads four FSR channels, applies per-channel calibration to estimate pounds, and sends newline-delimited, comma-separated force values at 9600 baud with a 100 ms loop delay.

On macOS, `GameManager` discovers USB modem ports and identifies the controller through a serial handshake. A background thread reads `System.IO.Ports.SerialPort`, timestamps each frame on host receipt, and queues it. The main thread drains readings into `GameplaySession`; the firmware supplies no timestamps or gameplay judgments.

Unity Input System polls A/S/D/F as synthetic 1/0 lane readings when no valid sensor frame has arrived for 0.5 seconds. It also drives UI interaction through `InputSystemUIInputModule`. Serial input bypasses Input System. Both gameplay input sources converge at `GameplaySession.Sample()`.

## Gameplay and analytics

`GameplaySession` detects presses above 0.6 and releases at or below 0.3. `NoteJudge` makes authoritative hit/miss decisions; visuals consume these decisions rather than judging notes independently. Unmatched presses count as off-note inputs.

Short-press records capture timing accuracy; long-press records summarize force and sustained effort. Force summaries are calculated incrementally without retaining raw traces, and gaps above 0.25 seconds break measurement continuity. Invalid input and interrupted runs follow cancellation rules rather than inventing successful holds.

At song end, `GameManager` finalizes and retains the run in `DataManager.Sessions`. The player can continue with remaining songs or finish early. Once all playlist songs have been attempted, Next is hidden.

## Persistence and system integration

Finish Session calls `DataManager.UploadAnalytics()`, which combines run counters and press records into one request to the authenticated `upload-analytics` Edge Function. Press records retain song IDs. The function saves the session and measurements and applies dynamic difficulty in one database transaction. A unique user/session UUID makes upload retries idempotent.

After a matching receipt, the client removes uploaded runs, refreshes difficulty settings, deletes the current download directory, and returns to Menu. Failed or unconfirmed uploads retain runs for retry. The web dashboard reads persisted sessions and measurements and manages playlists through `manage-playlists`.

Current limitations:

- Pending runs exist only in memory; exiting loses them, and starting a new play session clears them.
- The backend resolves the active playlist at upload time, not from a playlist snapshot captured at Start. Changing or deleting it during gameplay can misassociate or reject an upload.
- Uploaded playlist completion percentage remains null until its definition is agreed.

See [gameplay and analytics integration](specs/gameplay_analytics_implementation.md) for the analytics contract; deployed scoring behavior is defined by the database migrations.
