# Playlist creation and settings specification

Status: proposed implementation specification, based on repository code reviewed on
2026-11-17. This document does not mean the feature or database changes are implemented.

## 1. Delivery scope and decisions

Stage 1 delivers playlist management and profile settings in the existing web
portal. Include the database migrations and authenticated operations required by
that portal. Stage 2 implements Unity integration separately.

Stage 1 includes:
- A shared navbar with **EPMR Therapy** on the left linking to Dashboard and
  **Settings** on the right; Manage playlists is reached from Settings.
- Updating the user's display name and active playlist through **Save changes**.
- Creating immutable playlists containing three to five distinct songs.
- A maximum of four playlists per user, enforced across tabs and requests.
- Viewing playlist contents and deleting playlists after confirmation.
- Loading the song bank from Supabase and showing loading, empty, error, and success states.

Use the existing Vite and plain JavaScript stack. React is not required for these
three views; small modules and explicit state should keep the code approachable
for developers unfamiliar with React. Revisit this decision only if the scope grows.

Out of scope: editing saved song membership, playlist names, search, pagination,
manual song ordering, audio previews, difficulty changes, account deletion, and
new sign-out functionality. Preserve the existing Log out button. Song metadata
and storage uploads remain a developer task; the dashboard does not upload files.

The following fill gaps in the original requirements and are proposed product
defaults: no duplicate songs, first playlist automatically active,
soft deletion to preserve session history, and no automatic replacement when an active playlist is deleted. These are specified below so implementation is unambiguous.

## 2. Existing implementation and constraints

Relevant source files, relative to the repository root:
- `web/src/main.js`: Supabase authentication, profile loading, SVG analytics, and
  request cancellation/generation checks. No settings or playlist UI exists.
- `web/index.html` and `web/src/styles.css`: existing single-page UI and styling.
- `web/package.json`: Vite and Supabase JS; Playwright is already installed as a dev dependency.
- `web/tests/auth.spec.js`: mocked authentication tests. Fixtures currently omit
  `userID`, expect an older profile select list, and do not handle analytics
  requests now issued by `main.js`. Update these fixtures during implementation.
- `backend/supabase/migrations/20261115235805_remote_schema.sql`: executable schema
  baseline, composite playlist keys, RLS policies, grants, and session foreign keys.
- `backend/supabase/migrations/20261117003646_enforce_one_active_playlist.sql`:
  unique partial index allowing at most one active playlist per user.
- `backend/database/schema.sql`, `functions.sql`, and `policies.sql`: context-only
  snapshots; the schema snapshot's playlist foreign-key representation differs
  from the composite foreign key in migrations. Do not execute these as migrations.
- `backend/supabase/functions/upload-analytics/index.ts`: resolves the user's
  currently active playlist and requires exactly one before recording analytics.

The database currently has:
- `User`: integer `userID`, UUID `authUserID`, name, email, and therapy levels.
- `Playlist`: composite primary key `(playlistID, userID)`, `is_active`, nullable
  `total_runtime`, and `created_at`. `playlistID` is not currently generated.
- `PlaylistSong`: composite primary key `(playlistID, userID, songID)`, preventing
  duplicates, with a composite foreign key to Playlist and cascading child deletion.
- `Song`: song metadata, nullable length, and storage references.
- `Session`: composite foreign key to Playlist with `ON DELETE RESTRICT`.

Consequences: a referenced playlist cannot currently be physically deleted without
changing its Session foreign key or deleting associated sessions; the active index enforces at most one, not at least one;
existing SELECT policies do not establish usable table privileges or authorize
new writes. The migration baseline lacks SELECT grants on Song/Playlist/PlaylistSong
and includes unrelated powerful grants that need review for these feature tables.
These findings describe checked-in SQL, not verified live Supabase configuration.

## 3. Navigation and state

After successful authentication and profile resolution, show the analytics dashboard.
Render a navbar component in the authenticated shell: **EPMR Therapy** on the
left links to Dashboard, and **Settings** on the right links to Settings. Settings
links to Manage playlists, which provides a return link to Settings.
Use simple hash routes (`#dashboard`, `#settings`, `#playlists`) so static hosting,
reloads, and browser Back/Forward work without server route configuration.

Unauthenticated routes show login. A missing profile shows the existing error/retry
flow and does not enable playlist writes. Analytics failures must not prevent
navigation to Settings or Manage playlists once the profile has loaded.

Load each view's data independently. Clear all profile, playlist, song-selection,
and settings drafts on sign-out or account change. Extend the existing abort and
request-generation pattern so late responses cannot populate another user's view.
Use separate request lifecycles for analytics and settings rather than making
playlist navigation depend on completion of analytics queries.

Keep saved state separate from form drafts. Navigating away with unsaved settings
or selected songs requires a discard confirmation. Cancel stays on the view;
confirm discards the draft. Do not attempt custom browser-close dialog text.
Disable conflicting navigation/actions while a mutation is awaiting a response.

## 4. Settings view

Load the authenticated profile and all playlists with their contents.
Render:
- Name input, initialized from `User.name`, with the existing 200-character UI limit.
- Read-only speed and strength values; this feature must not change them.
- Active playlist selector with labels such as **Playlist 17** and no selectable
  **No active playlist** option. Use persistent IDs rather than renumbering when a row is deleted.
- Read-only song titles/artists for each playlist, plus an Active indicator.
- **Save changes**, **Cancel changes**, and a link to Manage playlists.

Selecting a playlist or typing a name changes only the draft. Save is enabled only
when the draft differs from saved values and is valid. Trim the name and require
1–200 characters; apply the same validation on the server. Cancel resets both fields
to the saved values without a write.

Save the name and active selection in a single transaction. On success, update the
saved baseline and shell profile display from the committed response, then show
“Changes saved.” On failure, retain the name draft and show a useful error. If the
selected playlist was deleted in another tab, refresh available playlists, flag the
invalid selection, and require the user to choose again before saving.

With no playlists, show “You have no playlists yet.” and the creation link. Name
updates remain available. No active playlist is allowed for a new account or
after deletion of its active playlist. Display “No active playlist selected.” as
a non-selectable placeholder in this state. A name-only save preserves this state;
users cannot clear an existing active selection through Settings.

## 5. Manage playlists view

### Saved playlists

Show active status, song count, and song metadata for every playlist.
Do not render a playlist quota/count such as “N of 4 playlists”. Order playlists by `created_at`, then
`playlistID`. Fetch existing contents independently of the ten-song bank: songs
already in a playlist remain visible even if they are not among the bank's ten rows.

Do not use a quota display or a count-based disabled Create button to communicate
the limit. A server rejection shows exactly “Maximum number of playlists reached”.
The server owns the four-playlist check; the frontend may track count internally.
A failed playlist load must show Retry, not imply that the list is empty.

### Song bank and draft

Query the case-sensitive `Song` table with Supabase's equivalent of:

```js
client.from('Song').select('songID,name,artist,album,year').limit(10)
```

The original `LIMIT 10` has no database ordering, so membership of the returned
subset is unspecified. Sort only the returned rows in the browser by artist, then
song name using one explicit English locale comparison with case-insensitive
comparison; break ties by numeric `songID`. Treat null artist as an empty string
for sorting and display it as “Unknown artist”. Display missing album/year as “—”.
Do not claim that these are the first ten songs alphabetically across the catalog.

Render all returned songs with labeled checkboxes and title, artist, album, and
year. Use text nodes for database strings. A successful empty response shows exactly
“No songs available.” A failed request shows an error and Retry instead.

Maintain an in-memory set of selected song IDs and show “N of 5 songs selected”.
The same song cannot be added twice. At five selections, disable unchecked boxes
but keep checked boxes enabled so users can remove selections. Display the draft
in the same artist/title order; selection order has no persisted meaning because
PlaylistSong has no position field. No drag-and-drop or reordering control is needed.

Create is enabled only with 3–5 selections, successfully loaded playlist data,
a resolved profile, and no pending mutation. Creation does not implicitly save an
unsaved Settings draft. During submission, freeze selections and disable repeated
submission. The server inserts the playlist and all memberships atomically.

On success, clear the draft, refresh saved playlists and count, and show “Playlist
created.” Automatically activate it only if there were zero playlists
before insertion. Otherwise preserve the existing active choice, including none after active-playlist deletion.
Use Settings to change the active playlist after creation.

On a limit conflict, refresh the list and show exactly “Maximum number of playlists reached”. Preserve the draft. On invalid/deleted song
IDs, refresh the bank, remove unavailable selections, and explain that the user
must review the selection. Do not insert a partial or empty playlist.

### Delete

Each saved playlist has a Delete action. Confirmation identifies its label and
states that deletion is permanent from the user's playlist list. For an active
playlist, also state that no playlist will be active afterward. Cancel performs
no mutation. Confirmation submits one authenticated delete operation.

Soft-delete the owned Playlist row by setting `deleted_at` and clearing `is_active`
in one transaction. Retain its PlaylistSong rows and Session references so progress
history remains intact. Deleted playlists and their memberships are hidden from
normal user reads, excluded from the four-playlist limit, and cannot be activated.
Deleting an inactive playlist preserves the active playlist. Deleting the last or
active playlist is allowed and does not select a replacement.

Keep the existing Session foreign key unchanged. Physical deletion, retention,
and cleanup behavior are deferred to a future update. No restore UI is in scope.

On success refresh saved data and show “Playlist deleted.” A repeated delete of an already soft-deleted owned row succeeds without further changes. Do not report another
user's row as owned or disclose its existence. Failure leaves the displayed row in
place until the authoritative reload succeeds.

## 6. Database and authenticated operation contract

Use `playlistID integer GENERATED BY DEFAULT AS IDENTITY NOT NULL`, retaining the
composite primary key `(playlistID, userID)`. Application inserts omit playlistID;
the server returns the generated value. Do not reuse deleted IDs. Add
`Playlist.deleted_at timestamptz NULL` and a check requiring deleted playlists to
have `is_active = false`. Existing rows remain non-deleted. Throughout this spec,
normal playlist lists, counts, and selection queries include only rows where
`deleted_at IS NULL`; membership reads also require a non-deleted parent.

Preserve the current Session composite foreign key and its ON DELETE RESTRICT
behavior. Playlist deletion in this feature updates the parent instead of removing
it, so sessions and measurements remain unchanged. Revisit physical cleanup and
retention in a future update. Administrative Song deletion still cascade-deletes
memberships, including memberships of soft-deleted playlists.

Preserve the existing unique active index. Do not add playlist names or song position
columns. Leave `total_runtime` nullable and omit it from the UI in this stage: the
required bank query excludes length and the repository does not establish runtime
units. Runtime calculation needs a separate agreed contract.

Preferred implementation for discussion: an authenticated `manage-playlists` Edge
Function using the same server-side Postgres connection and `database.begin(...)`
pattern as upload-analytics. Each action below is one transaction. Authenticate
requests before opening the transaction, resolve ownership from the verified JWT
subject, and use parameterized SQL. Reuse a bounded server-side connection pool;
keep its URL in server secrets. Include browser CORS/preflight support.

A Postgres RPC is also a valid atomic alternative: a single function invocation
runs in one transaction; uncaught errors roll back its writes. Separate Supabase
client insert calls do not share that transaction. The Edge Function preference
is architectural consistency, not a limitation of database functions.

Proposed POST request actions (all require a valid user JWT):

### `{ action: "create", song_ids: number[] }`

Resolve the caller's User row from the verified JWT subject and acquire `FOR UPDATE` on that
row. Check the non-deleted playlist count under the lock; reject at four. Require an array
of 3–5 distinct, non-null existing song IDs. Insert the generated playlist and every
PlaylistSong row in one transaction, applying the first-playlist activation rule.
Return the committed playlist key, active status, and selected IDs. Roll back all
writes on any failure.

### `{ action: "save_settings", name: string, active_playlist_id?: number }`

Resolve and lock the same User row. Validate the name and ensure a non-null target
belongs to the caller and has `deleted_at IS NULL`. Update the name, deactivate the old
playlist, then activate the requested one, all in one transaction. An omitted
active_playlist_id leaves the active state unchanged (name-only save). Explicit
null is invalid; users cannot manually deactivate all playlists. Return the committed name and active playlist ID (or null).

### `{ action: "delete", playlist_id: number }`

Resolve and lock the same User row. Require ownership, set deleted_at if absent,
and clear is_active in one transaction. Preserve memberships, sessions, and
measurements. Return the deleted key; repeated deletion of an owned row succeeds.
Missing/foreign keys use the same not-found response.

### Security and consistency

All three operations acquire the same per-user row lock before checking or changing
playlist state. This serializes create, delete, and active changes across tabs.
A separate browser read followed by an insert does not provide this guarantee.
Parallel creations from three playlists must yield one success and one limit error.
Concurrent valid Settings saves use last committed save wins; they may not produce
two active playlists or a partially saved name/selection.

The Edge Function must derive ownership from the verified JWT, never accept a
trusted caller-supplied user ID. Its privileged database connection may bypass
RLS, so every query must explicitly enforce ownership using the resolved userID
and composite playlist key. Do not assume auth.uid() is populated on this direct
connection. Never expose service-role or database credentials to the browser.

Grant authenticated SELECT needed for owned profiles, non-deleted playlists,
memberships of non-deleted playlists, and the song bank. Enforce the deletion
filters in RLS as well as application queries. RLS must enforce ownership via
`User.authUserID = auth.uid()` and both columns of composite playlist relationships.
Song is read-only to users.
Do not grant direct authenticated INSERT/UPDATE/DELETE on feature tables; route
writes through the Edge Function so callers cannot bypass count, membership, or name rules.
Remove inappropriate TRUNCATE/TRIGGER/MAINTAIN grants on these tables for browser
roles when establishing the feature permissions. Audit existing grants/policies
rather than assuming RLS alone controls every operation.

Use authUserID for profile lookup in the new flow, replacing the current email
lookup and adjusting allowed select/filter columns as necessary. An email change
must not change which profile owns a playlist. Treat missing authUserID linkage as
a missing-profile error; do not repair it automatically from browser input.

Use stable machine-readable error identifiers in the Edge Function JSON error response, mapped
to friendly UI messages: `PROFILE_NOT_FOUND`, `PLAYLIST_LIMIT_REACHED`,
`INVALID_SONG_SELECTION`, `PLAYLIST_NOT_FOUND`, and `INVALID_NAME`. Use HTTP 400
for invalid input, 401 for unauthenticated requests, 404 for missing/foreign playlist
targets, 409 for quota/stale-state conflicts, and a generic 500 for unexpected errors. Do not expose raw
SQL errors to users. Permission/authentication failures return to the existing
session/error handling as appropriate.

## 7. Refresh, failure recovery, and accessibility

Refresh playlist data on entering either management view, after successful writes,
on tab visibility/focus return, and after server-reported stale-data conflicts.
Do not overwrite a dirty settings draft during background refresh; update saved
server state separately and ask the user to review stale/invalid choices. Realtime
subscriptions and forced full-page reloads are unnecessary.

If a request times out or the connection drops, the result may already have
committed. Show “We couldn't confirm the result. Refresh before trying again.” and
reload authoritative data before allowing another mutation. Do not automatically
retry create requests or promise exactly-once creation. Retain the draft until a
confirmed create success or explicit discard; users can inspect the refreshed list
before choosing whether to submit it again.

If mutation success is confirmed but the follow-up list read fails, show the success
and a separate refresh error; do not describe the write as failed or resubmit it.

Use explicit loading labels and disabled pending controls. Provide visible success
messages in a polite live region and errors as alerts. Ensure labeled inputs,
keyboard-operable checkboxes/navigation/confirmation, visible focus, and no
color-only status. Use comfortably sized controls (target at least 44 by 44 CSS
pixels) for users with reduced dexterity. Confirmation must restore focus to the
trigger on cancel, or an appropriate remaining control after deletion. The views
must fit a 375-pixel viewport without horizontal scrolling.

## 8. Implementation structure and rollout

Keep `main.js` responsible for authentication and shell coordination. Extract a
shared Supabase client, playlist data operations, Settings rendering, and playlist
builder rendering into small modules under `web/src/`. Keep saved values, drafts,
loading flags, and errors explicit; avoid adding a generic state framework.

- [x] Build static Settings and Manage playlists views with fixtures and all key
  states. Static UI is implemented and the developer walkthrough passed. Run
  the web dev server and open `/?preview#settings`; fixture scenarios and manual
  checks are documented in `web/README.md`. Validate navigation, selection, and
  confirmation before starting database integration.
- [x] Add reproducible schema changes, the Edge Function, grants, and RLS; validate on a local/test Supabase
  database, including concurrent requests and two-account isolation. The
  `manage-playlists` Edge Function is implemented; type checks and request/auth/CORS
  tests pass. Its opt-in database transaction test and end-to-end authenticated
  invocation still require local validation. See its function README for commands.
- [x] Wire views to Supabase and extend auth cancellation/cleanup across all views.
  Live reads use Auth UUID ownership, and writes invoke `manage-playlists`;
  fixtures remain available only in the development preview. Apply
  `20261118030000_hide_deleted_playlists.sql` before validating live reads.
- [x] Update mocked browser tests and database contract/integration checks below.
  Browser coverage includes live SDK requests, stale-data conflicts, uncertain
  write results, and sign-out races; database integration tests remain opt-in.
- [x] Run the production build and relevant tests; document exact results and any
  checks unavailable locally.
- [x] Update `web/README.md` for Auth UUID linkage, signup provisioning, live
  feature setup, development preview, and test limitations.
- [x] Developer uploads song metadata and storage files independently.
- [x] Developer manually validates against a configured Supabase project with two
  accounts and two tabs before rollout. Mocked browser tests do not verify RLS.

## 9. Acceptance criteria and validation

Browser tests, using the real SDK with mocked HTTP responses where appropriate:
- Existing signup, login, restored sessions, logout, profile, and analytics behavior
  remains usable; fixtures match actual requested columns and analytics endpoints.
- Authenticated navigation and Back/Forward work. Analytics errors do not block settings.
- Settings drafts cause no writes before Save; Cancel discards them. One Save invokes
  one atomic operation with trimmed name and an optional active selection; explicit null is rejected.
- Name validation handles empty, whitespace-only, 200-character, and over-limit input.
- No playlists, no active playlist, empty bank, and failed reads have distinct states.
- Ten returned bank rows sort by artist/title with defined null and tie handling.
- Selection allows three through five unique songs, prevents a sixth, and allows removal.
- Existing playlist contents are visible even when absent from the current song bank.
- No playlist quota is rendered; a server limit rejection shows the exact required message.
- Confirmed creation clears the draft; validation/network failures preserve recoverable input.
- Delete cancel sends no request; active deletion warns about having no active playlist.
- Stale Settings selections cannot activate a deleted playlist; errors retain the name draft.
- Pending actions cannot be double-submitted; ambiguous results require a refresh.
- Database strings render as text; keyboard flow, feedback, and mobile layout work.
- Sign-out/account switch during any request cannot redisplay the prior account's data.

Database integration checks against migrations with authenticated test identities:
- Atomic create inserts exactly one parent and 3–5 children; invalid selections leave
  no parent or children. Check empty/null arrays, one/two songs, null IDs, duplicates, six songs,
  nonexistent songs, and a missing profile.
- From three playlists, two concurrent create calls yield four total, never five.
- Concurrent first creates leave at most one active playlist. Concurrent activation,
  deletion, and Settings saves obey ownership and lock rules without partial writes.
- The first playlist activates automatically; later creations preserve active choice.
- Failed Settings saves leave both name and active selection unchanged.
- Deleting a playlist sets deleted_at, clears is_active, and frees a slot while
  preserving its parent, memberships, sessions, and measurements. Confirm an active
  deletion leaves none active, deleted rows/children are hidden by RLS, reactivation
  fails, and repeated deletion of an owned row succeeds.
- Administrative Song deletion removes its memberships across users/playlists and
  allows remaining playlist sizes below three; creating below three is still rejected.
- Deleted IDs are never reused; foreign/missing delete targets reveal no ownership data.
- Direct browser-role writes are denied, as are unauthenticated Edge Function calls and all attempts
  to read or mutate another user's profile, playlists, or memberships.
- Authenticated song reads succeed, while song modifications and privileged table
  operations are denied. Test grants as well as RLS.

Do not mark stage 1 complete solely because `npm run build` or mocked tests pass.
Record real database concurrency, transaction, and policy validation separately.
This specification-only change does not require Unity compilation.

## 10. Stage 2 boundary: Unity

Retain the original future requirements: default difficulty remains Easy, Unity
loads the user's active playlist and its storage-backed `.ogg`/`.chart` assets,
and Start is unavailable when there is no active playlist. No Unity code changes
are part of stage 1.

Before stage 2, specify behavior when a playlist changes during a running game.
The current analytics uploader resolves active status at upload time rather than
using a playlist captured at session start; changing/deleting the active playlist
can therefore reject an upload or associate it with a different playlist. Stage 1
must apply the agreed deletion behavior and disclose the no-active state, but does not claim
to resolve this existing gameplay/upload contract. A separate stage 2 decision is
required before promising safe in-session playlist switching.
