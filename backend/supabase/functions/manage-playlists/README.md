# Testing manage-playlists

Requires Deno 2. Run from this directory. If Deno is not installed, replace
`deno` in the commands below with `npm exec --yes --package=deno -- deno`.

Type check and request/auth/CORS tests (no database required):

```sh
deno check index.ts
deno test --allow-env actions.test.ts runtime.test.ts
```

Database integration test: start local Supabase with migrations applied and set
`MANAGE_PLAYLISTS_TEST_DB_URL` to its privileged database connection URL.

```sh
deno test --allow-env --allow-net database.test.ts
```

The database test skips when the variable is unset. It creates and removes its own
fixtures; use a disposable local database. Tests do not reset the database.

For manual endpoint testing, run from `backend/`:

```sh
supabase functions serve manage-playlists
```

Invoke using a signed-in user's access token.
