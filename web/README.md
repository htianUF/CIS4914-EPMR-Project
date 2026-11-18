# EPMR Therapy web dashboard

Requires Node.js 22.12+.

```sh
cd web
npm ci
npm run dev
```

Set `VITE_SUPABASE_URL` and `VITE_SUPABASE_PUBLISHABLE_KEY` in `.env.local` to
override `src/config.js`. These are public browser settings; server secrets belong
in Supabase, never in `VITE_` variables.

## Backend setup

For local use, start Supabase, then serve the Edge Function from `backend/`:

```sh
supabase functions serve manage-playlists
```

## Dashboard and settings

Normal sign-in loads live data. **EPMR Therapy** opens Dashboard; **Settings** opens
name/active-playlist settings and links to Manage playlists. Settings save only
on **Save changes**. Playlists require 3–5 songs and are immutable after creation;
confirmed deletion hides them while preserving progress history.

## Checks

```sh
npm run build
npx playwright install chromium
npm test
```

Browser tests use the real SDK with mocked Auth, database, and function HTTP
responses. They do not verify live RLS, database transactions, or deployed secrets.
Before rollout, test normal sign-in against your local Supabase data: save a name

and active choice, reload, create/delete playlists, check two tabs competing for
the fourth slot, and confirm a second account cannot read another user's data.
Deleted playlists and memberships must be hidden by database policies.

Deploy `web/dist` with a static HTTPS host. Do not serve the source directory
without Vite or open index.html as a local file.

## Development fixture preview

`http://localhost:5173/?preview#settings` uses temporary fixtures without signing in
or contacting Supabase. The preview is available only through the dev server;
normal sign-in uses live data. Append `#settings` or `#playlists` to these scenarios:
- `?preview=empty` / `?preview=no-active`: no playlists / no active playlist.
- `?preview=limit`: the four-playlist limit error.
- `?preview=empty-bank` / `?preview=loading` / `?preview=error`: song bank states.
- `?preview=playlist-loading` / `?preview=playlist-error`: playlist read states.
- `?preview=save-error` / `?preview=create-error` / `?preview=delete-error`: write failures.
