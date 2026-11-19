# Dynamic difficulty and playlist sessions

One session spans Start through Finish Session, including repeated songs. Per-song engines retain song-relative timestamps. Upload saves one combined session. completionPercentage is null; TODO: define playlist completion.

## Measurements

ShortPress and LongPress store songID. totalNotesSpawned counts spawned notes; totalNotesHit is the sum of both press-record counts; totalNotesPressed counts physical press edges, including unmatched inputs. offnoteHits counts genuinely unmatched edges (canceled holds are not off-note inputs).

perfect_sp is the fraction of recorded ShortPress hits with accuracy <= 0.2, or zero without short hits. Accuracy is world-distance error, lower is better. maxStrength is the average of per-lane maximum LongPress maxForce values over measured lanes only; absent measurements produce null.

Force samples are not retained. Incremental zero-order integration preserves maximum force, covered-time average, and longest sustained interval; gaps above 0.25 seconds break continuity. Disconnect and unfinished holds retain existing cancellation behavior.

## Scoring

Let P = perfect_sp, N = totalNotesSpawned, H = totalNotesHit, O = offnoteHits, and M = max(0, N-H).

\[Q=P-\frac{M}{N}-\frac{O}{N},\qquad
\Delta=\begin{cases}+1&Q\ge0.8\\-1&Q<0.8.\end{cases}\]

\[s_{next}=\min(9,\max(0,s_{current}+\Delta)).\]

For N=0 both levels remain unchanged. Otherwise high scores increase speed and low scores decrease it. Specifically, no recorded short hits gives P=0 and therefore a decrease. A perfect session without penalties scores 1; P=0.9 with a 0.1 missed-note fraction scores 0.8 and increases speed.

When maxStrength exists, next strength_level is maxStrength + 1.5 rounded to nearest whole pounds, halves upward; otherwise retain current strength. For example 6.2 + 1.5 = 7.7 rounds to 8.

The perfect ratio rewards timing; normalized missed-note and unmatched-input penalties discourage omissions and extra presses. Binary +/-1 is a design choice for simplicity under time constraints, not a clinically validated progression rule. Sensor calibration remains required to interpret force as pounds; keyboard input is synthetic.

## Integration

New-user defaults 0 and 5 are a temporary fixture. TODO: replace with an intake form. Difficulty charts map 0–3 Easy, 4–6 Medium, 7–9 Hard; every lane speed is 4. Strength supplies the hold target. Changes apply between sessions.

upload-analytics accepts a one-element song_runs array with session and combined short_presses/long_presses. Session includes client_session_id, total_notes_spawned, total_notes_pressed, offnote_hits and snapshot levels. Presses include song_id. Existing snake_case transport naming remains. update_dynamic_difficulty accepts session_id and derives inputs from saved analytics. A shared transactional SQL function applies levels once, with a locked user row and session marker. A unique user/client UUID makes upload retries idempotent.

Historical song IDs and unavailable summaries remain null. Old force traces are dropped by migration. Deploy the migration before the updated functions and Unity client; old upload clients are incompatible.

### When difficulty updates execute

Selecting **Finish Session** makes Unity call `upload-analytics`. That edge function saves the session and press records, then calls the SQL function `apply_dynamic_difficulty` within the same transaction, before committing.

The `update_dynamic_difficulty` edge endpoint is currently unused by the normal gameplay flow; it executes only when explicitly called, such as manually with an authenticated request containing `session_id`. It calls the same SQL function. Calling it after a successful upload does not apply another adjustment because the session's `difficulty_applied` marker prevents duplicate updates.
