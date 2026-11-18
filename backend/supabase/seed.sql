-- Development-only fixtures, applied after migrations by `supabase db reset`.
-- Login: jeff@example.com
-- Password: DummyTherapy123! or password123 (new)
-- Run on a fresh development database; this seed is not intended to be rerun
-- against existing data. These songs have metadata only, with no playable files.

BEGIN;

-- Supabase normally installs pgcrypto in extensions. Use it for the bcrypt hash
-- required by Auth; the known dummy password is never stored as plaintext there.
CREATE EXTENSION IF NOT EXISTS pgcrypto WITH SCHEMA extensions;

DO $seed$
DECLARE
  dummy_auth_id CONSTANT uuid := '49140000-0000-4000-8000-000000000001';
  dummy_email CONSTANT text := 'jeff@example.com';
  account_created_at CONSTANT timestamptz := '2026-11-14 12:00:00-05';
  dummy_user_id integer;
  dummy_playlist_id integer;
  dummy_song_id integer;
  dummy_session_id integer;
  session_started_at timestamptz;
  session_day integer;
  note_index integer;
  short_accuracy numeric;
  hold_duration numeric;
  hold_start_seconds numeric;
  base_force numeric;
  song_name text;
BEGIN
  -- Inserting the Auth user fires handle_new_user(), which creates public.User
  -- with authUserID linked to this UUID and the name from raw_user_meta_data.
  INSERT INTO auth.users (
    instance_id, id, aud, role, email, encrypted_password,
    email_confirmed_at, raw_app_meta_data, raw_user_meta_data,
    is_super_admin, is_sso_user, is_anonymous,
    confirmation_token, recovery_token, email_change,
    email_change_token_new, email_change_token_current, reauthentication_token,
    created_at, updated_at
  ) VALUES (
    '00000000-0000-0000-0000-000000000000',
    dummy_auth_id, 'authenticated', 'authenticated', dummy_email,
    extensions.crypt('password123', extensions.gen_salt('bf')),
    account_created_at,
    '{"provider":"email","providers":["email"]}'::jsonb,
    '{"name":"Jeff Demo"}'::jsonb,
    false, false, false,
    '', '', '', '', '', '',
    account_created_at, account_created_at
  );

  -- Email/password login also needs the matching provider identity. Auth will
  -- create auth.sessions and refresh tokens when the user actually signs in.
  INSERT INTO auth.identities (
    id, user_id, provider_id, identity_data, provider, created_at, updated_at
  ) VALUES (
    '49140000-0000-4000-8000-000000000002',
    dummy_auth_id, dummy_auth_id::text,
    jsonb_build_object(
      'sub', dummy_auth_id::text,
      'email', dummy_email,
      'email_verified', true,
      'phone_verified', false
    ),
    'email', account_created_at, account_created_at
  );

  UPDATE public."User"
  SET speed_level = 2,
      strength_level = 3,
      created_at = account_created_at
  WHERE "authUserID" = dummy_auth_id
  RETURNING "userID" INTO STRICT dummy_user_id;

  INSERT INTO public."Playlist" ("userID", is_active, created_at)
  VALUES (dummy_user_id, true, account_created_at)
  RETURNING "playlistID" INTO dummy_playlist_id;

  FOREACH song_name IN ARRAY ARRAY['Morning Rhythm', 'Steady Steps', 'A Little Stronger']
  LOOP
    INSERT INTO public."Song" (name, artist, album, genre, year)
    VALUES (song_name, 'EPMR Demo Band', 'Therapy Sessions', 'Demo', 2026)
    RETURNING "songID" INTO dummy_song_id;

    INSERT INTO public."PlaylistSong" ("playlistID", "userID", "songID")
    VALUES (dummy_playlist_id, dummy_user_id, dummy_song_id);
  END LOOP;

  -- Exactly two gameplay sessions: Nov 15 and Nov 16 at noon Eastern time.
  -- Each contains 10 short presses and 10 long presses across lanes 0 through 4.
  FOR session_day IN 0..1 LOOP
    session_started_at := timestamptz '2026-11-15 12:00:00-05'
      + session_day * interval '1 day';

    INSERT INTO public."Session" (
      "userID", "playlistID", datetime, "speedLevel", "strengthLevel",
      "completionPercentage", "createdAt", "totalNotes"
    ) VALUES (
      dummy_user_id, dummy_playlist_id, session_started_at, 2, 3,
      100, session_started_at + interval '1 minute', 20
    ) RETURNING "sessionID" INTO dummy_session_id;

    FOR note_index IN 0..9 LOOP
      -- Deterministic, mixed timing accuracy: averages 60.5% then 75.5%.
      -- ShortPress stores percentage accuracy; LongPress instead stores force
      -- and hold duration, so vary those measurements independently below.
      short_accuracy := 45 + session_day * 15 + ((note_index * 7) % 40);
      INSERT INTO public."ShortPress" (
        "sessionID", "userID", accuracy, lane, "startTime"
      ) VALUES (
        dummy_session_id, dummy_user_id, short_accuracy, note_index % 5,
        session_started_at + (2 + note_index * 5) * interval '1 second'
      );

      hold_duration := 0.5 + (note_index % 5) * 0.15;
      hold_start_seconds := 3 + note_index * 5;
      base_force := 0.8 + session_day * 0.3 + (note_index % 5) * 0.1;

      INSERT INTO public."LongPress" (
        "sessionID", "userID", duration, "maxForce",
        "secondsSustainedAboveTargetForce", "avgForce",
        "allForcePoints", lane, "startTime"
      ) VALUES (
        dummy_session_id, dummy_user_id, hold_duration, base_force + 0.2,
        -- Sample target force: 1.0. Samples represent three equal hold segments.
        hold_duration * (
          CASE WHEN base_force >= 1.0 THEN 1 ELSE 0 END
          + CASE WHEN base_force + 0.1 >= 1.0 THEN 1 ELSE 0 END
          + CASE WHEN base_force + 0.2 >= 1.0 THEN 1 ELSE 0 END
        ) / 3,
        base_force + 0.1,
        -- Force-point timestamps are seconds relative to session start, matching
        -- the analytics uploader. startTime itself is an absolute timestamp.
        jsonb_build_array(
          jsonb_build_object('value', base_force, 'timestamp', hold_start_seconds),
          jsonb_build_object('value', base_force + 0.1, 'timestamp', hold_start_seconds + hold_duration / 3),
          jsonb_build_object('value', base_force + 0.2, 'timestamp', hold_start_seconds + hold_duration * 2 / 3),
          jsonb_build_object('value', 0, 'timestamp', hold_start_seconds + hold_duration)
        ),
        note_index % 5,
        session_started_at + hold_start_seconds * interval '1 second'
      );
    END LOOP;
  END LOOP;
END;
$seed$;

COMMIT;
