# EPMR user portal

A small standalone web app for the Unity project. Users sign in with Supabase
Auth email/password, see `name`, `speed_level`, and `strength_level` from the
existing case-sensitive `public."User"` table, and log out. No profile values are
hardcoded. The Unity files do not need changes.

## Run

Requires Node.js 22.12+ (Node 24 recommended).

```sh
cd web
npm ci
npm run dev
```

Open the local URL printed by Vite. The supplied Supabase project URL and
publishable key are already configured in `src/config.js`. To use a different
project, copy `.env.example` to `.env.local`, change the two values, and restart
Vite. These `VITE_` settings are public browser configuration. Never put a secret
or service-role key in them.

## Supabase setup

The project API confirmed that `User` has the three profile columns, `email`, and
integer `userID`; it does not have `id` or `auth_user_id`. Anonymous SELECT is currently
denied. The publishable key cannot inspect management metadata, existing RLS
policies, or Auth users, so authenticated access and email linkage still require
verification by the project administrator.

1. In Supabase Authentication, enable email/password sign-in. Create or invite
   each account through Supabase Auth and complete email confirmation/password
   setup. A row in `User` alone does **not** create a Supabase Auth account; this
   portal does not authenticate against a custom password column.
2. Ensure each account has exactly one `public."User"` row with an `email` that
   exactly matches its Auth email. Keep that value in sync if email changes.
   `userID` is not assumed to equal `auth.users.id`.
3. Review and run `supabase-access.sql` in the SQL Editor. It enables RLS and
   grants authenticated reads of the four needed columns, using the signed JWT
   email to enforce ownership. Restrictive policies prevent broader existing
   SELECT policies from granting access to other users' rows. Review effects on
   other authenticated clients that use this table before applying. The script
   is transactional and intended to run once.
4. Check that any existing role/column grants and other application policies are
   appropriate. Do not enable anonymous reads to make login work.
5. Test with two real accounts: each sees its own profile, and a direct request
   for the other account's email returns no rows. Anonymous reads must fail or
   return no rows. A missing profile must show an error with logout available.

No database changes or test accounts were created automatically. An administrator
must apply/verify the RLS setup before this is deployed for users.

## Build and test

```sh
npm run build
npx playwright install chromium
npm test
npm run preview
```

Browser tests mock Supabase HTTP responses while running the real Supabase SDK.
They cover login, the query's table/columns/owner filter, restored sessions,
logout, errors, and an in-flight query finishing after logout. They do not verify
the live database policies or real account credentials.

Deploy the generated `web/dist` folder with any static host over HTTPS. The
relative asset base supports hosting under a repository subpath. The `web` source
folder itself requires Vite; do not serve it directly or open `index.html` as a
local file. This app uses Supabase's persistent browser session and token refresh.

## Self-service registration

Choose **Create an account**, enter your name, email, password (at least six
characters; the project's stronger password rules still apply), and matching
confirmation, then submit. Check your email and confirm the account before
signing in. Username on the sign-in form remains your email address. Existing
accounts should sign in with their existing password. Signup responses do not
reveal whether an address is registered. No deletion feature is included.

In Supabase, enable email signup and configure Authentication → URL Configuration
with the deployed portal as Site URL (and the appropriate development URL when
testing). Confirmation uses that configured Site URL. Verify email delivery and
rate limits before opening registration to users. No server key is needed.

**Profile provisioning remains an administrator step.** Registration creates a
Supabase Auth account and stores the submitted name in Auth metadata; it does
not insert into `public."User"`. Provide exactly one matching email profile row
and apply/verify the existing read policies. Until then the user can authenticate
but sees a missing-profile message with retry and logout. Therapy levels must
come from the database, not signup metadata. Automated provisioning requires a
separately reviewed database trigger/function with access to the full schema.

Registration browser tests cover password mismatch, confirmation (including an
obfuscated existing-user response), server failure, and immediate-session mode.
Tests mock HTTP responses; no real accounts or database records are created.

## Static Settings and Manage playlists preview

Run `npm run dev`, then open `http://localhost:5173/?preview#settings`.
This development-only preview skips sign-in and uses in-memory fixtures; it does
not authenticate or write to Supabase. Settings and playlist views after normal
sign-in also use temporary fixture playlists at this milestone. Name saves update
only the visible browser profile. All changes reset on reload/sign-out.

The navbar's **EPMR Therapy** link opens Dashboard; **Settings** opens Settings.
From Settings, choose **Manage playlists**. Try saving/canceling settings, selecting
3–5 songs, creating a playlist, and confirming/canceling deletion of the active
playlist. Leaving a dirty form requires confirmation.

Fixture URLs (append `#settings` or `#playlists`):
- `?preview=empty`: no playlists; first creation becomes active.
- `?preview=no-active`: playlists exist but none is active.
- `?preview=limit`: four playlists; creation shows the required limit error.
- `?preview=empty-bank`: no songs available.
- `?preview=loading`: static song loading state.
- `?preview=error`: song failure state; Retry restores the fixture bank.
- `?preview=playlist-loading` / `?preview=playlist-error`: playlist loading/failure states.
- `?preview=save-error` / `?preview=create-error` / `?preview=delete-error`: mutation
  failures that preserve drafts or saved playlists.

Please manually walk through these states, keyboard navigation, browser Back/Forward,
and a narrow mobile viewport before database integration. Server enforcement,
cross-tab synchronization, and persistence belong to the next milestone.
