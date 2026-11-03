# Strength meter sequence

`NoteSpawner` creates and configures the note. The note itself creates the strength
meter when gameplay accepts its first hit, provided it has a `LongNote` component
and its duration is **strictly greater than 2,000 ms**. A missed note creates no
meter. The meter appears at `strengthMeterSpawnPoint` and remains stationary.

## Creation and force rendering

```mermaid
sequenceDiagram
    participant Input as Sensor / keyboard
    participant GM as GameManager
    participant Session as GameplaySession
    participant Spawner as NoteSpawner
    participant Owner as Note (owning long note)
    participant Meter as StrengthMeter instance
    participant Bar as Bar Transform / SpriteRenderer

    Spawner->>Owner: Instantiate note and Initialize(...)
    Spawner->>Owner: ConfigureStrengthMeter(prefab, spawnPoint)
    Note over Owner,Meter: No meter during note travel

    Input->>GM: Lane force reading
    GM->>Session: Sample(lane, time, force) via SampleInput
    Note over Session: Reject invalid, stale, or duplicate samples
    opt First accepted press successfully hits the long note
        Session->>GM: Judged(note, result) → OnJudged
        GM->>Spawner: RegisterHit(note.Id)
        Spawner->>Owner: RegisterHit()
        Owner->>Owner: ConsumeHead()
        opt Duration > 2000 ms and meter configuration exists
            Owner->>Meter: Instantiate prefab at strengthMeterSpawnPoint
            Meter->>Meter: Awake() → SetForce(0, 1)
            Meter->>Bar: Cache authored full size and bottom, then start empty
            Owner->>Owner: Retain meter instance for cleanup
        end
    end

    Session->>GM: ForceSampled(lane, force) → OnForceSampled
    GM->>Spawner: UpdateStrengthMeters(lane, force, session.target_force)
    loop Each existing note in the matching lane
        Spawner->>Owner: UpdateStrengthMeter(force, targetForce)
        opt Note still owns a meter
            Owner->>Meter: SetForce(force, targetForce)
            Meter->>Meter: fill = clamp(force / targetForce, 0, 1)
            Meter->>Bar: Scale height and adjust position to keep bottom fixed
            Meter->>Bar: Preserve width and enable renderer only if fill > 0
        end
    end
    Note over Session,Bar: Repeat for each accepted sample, without smoothing.<br/>The hit-triggering sample updates the newly created meter.
```

Full height is the bar's authored prefab height. Invalid force or a nonpositive or
nonfinite target produces an empty bar. Sensor readings use the session's force
units; keyboard input currently supplies force `1` (about 14% fill for a target of
`7`).

## Destruction: whichever happens first

```mermaid
sequenceDiagram
    participant GM as GameManager
    participant Session as GameplaySession
    participant Spawner as NoteSpawner
    participant Owner as Note (owning long note)
    participant Meter as StrengthMeter instance
    participant Unity as Unity lifecycle

    alt Player releases the matching lane first
        GM->>Session: Sample(lane, time, force)
        Session->>GM: InputEdge(lane, false, ...) → OnInputEdge
        GM->>Spawner: ReleaseStrengthMeters(lane)
        Spawner->>Owner: ReleaseStrengthMeter() for matching-lane notes
        Owner->>Unity: Destroy(meter gameObject)
        Owner->>Owner: Clear meter reference
        Session->>GM: ForceSampled(lane, force)
        Note over GM,Meter: Subsequent force forwarding finds no meter to update
    else Note is destroyed first
        alt Hit sustain finishes or missed tail clears cleanup distance
            Owner->>Unity: Destroy(note gameObject) from Update()
        else Playback stops or restarts
            GM->>Spawner: StopSpawning() or StartSpawning(...)
            Spawner->>Unity: Destroy(note gameObject)
        else Scene teardown or external destruction
            Unity->>Unity: Destroy note gameObject
        end
        Unity->>Owner: OnDestroy()
        Owner->>Owner: ReleaseStrengthMeter()
        Owner->>Unity: Destroy(meter gameObject)
        Owner->>Owner: Clear meter reference
    else Lane input becomes unavailable first
        GM->>Session: Unavailable(lane, time) or invalid Sample(...)
        GM->>Session: IsAvailable(lane)
        Session-->>GM: false
        GM->>Spawner: ReleaseStrengthMeters(lane)
        Spawner->>Owner: ReleaseStrengthMeter() for matching-lane notes
        Owner->>Unity: Destroy(meter gameObject)
        Owner->>Owner: Clear meter reference
    end
    Unity->>Meter: Destroy instance and its bar child
```

`Note` owns cleanup; `StrengthMeter` has no destruction timer. Release cleanup
leaves the note alive. Cleanup is safe to repeat, and pressing again cannot
recreate a meter for an already-hit note. `Destroy` is scheduled using Unity's
normal deferred destruction; the owner clears its reference immediately.
