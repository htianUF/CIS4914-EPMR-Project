import "@supabase/functions-js/edge-runtime.d.ts";
import { withSupabase } from "@supabase/server";
import postgres from "npm:postgres@3.4.7";

import { validSessionUpload } from "./validation.ts";

type JsonObject = Record<string, unknown>;

interface SongRun {
  session: {
    datetime: string;
    client_session_id: string;
    total_notes_pressed: number;
    offnote_hits: number;
    speed_level: number;
    strength_level: number;
    completion_percentage: number | null;
    total_notes_spawned: number;
  };
  short_presses: JsonObject[];
  long_presses: JsonObject[];
}

class UploadError extends Error {
  status: number;

  constructor(message: string, status: number) {
    super(message);
    this.status = status;
  }
}

// One playlist session per request; counters and force metrics are validated here.
// Press offsets remain song-relative under the current timestamp convention.
let database: ReturnType<typeof postgres> | undefined;

function getDatabase() {
  const url = Deno.env.get("SUPABASE_DB_URL");
  if (!url) throw new Error("SUPABASE_DB_URL is not configured");
  database ??= postgres(url, { max: 1, prepare: false });
  return database;
}

export default {
  fetch: withSupabase({ auth: "user" }, async (req, ctx) => {
    if (req.method !== "POST") {
      return Response.json({ error: "Use POST" }, {
        status: 405,
        headers: { Allow: "POST" },
      });
    }

    let body: { song_runs?: SongRun[] } | null;
    try {
      body = await req.json();
    } catch {
      return Response.json({ error: "Invalid JSON" }, { status: 400 });
    }
    if (!Array.isArray(body?.song_runs) || body.song_runs.length === 0) {
      return Response.json({ error: "Expected a nonempty song_runs array" }, {
        status: 400,
      });
    }

    const songRuns = body.song_runs;
    for (const songRun of songRuns) {
      if (!songRun?.session || typeof songRun.session !== "object" ||
        Array.isArray(songRun.session) || !Array.isArray(songRun.short_presses) ||
        !Array.isArray(songRun.long_presses)) {
        return Response.json({
          error: "Each song run needs a session object and short_presses/long_presses arrays",
        }, { status: 400 });
      }
    }

    if (songRuns.length !== 1 || !validSessionUpload(songRuns[0])) {
      return Response.json({ error: "Invalid playlist session measurements, IDs, or counts" }, { status: 400 });
    }

    const authUserID = ctx.jwtClaims?.sub;
    if (!authUserID) {
      return Response.json({ error: "Authentication required" }, { status: 401 });
    }

    let operation = "connect to database";
    let songRunIndex: number | null = null;
    try {
      // This connection uses the server's database role, bypassing RLS
      // Resolve ownership exclusively from the verified JWT, inside the transaction.
      // Atomically inserts session data into tables.
      const results = await getDatabase().begin(async (sql) => {
        operation = "resolve user";
        const users = await sql<{ userID: number }[]>`
          SELECT "userID" FROM public."User"
          WHERE "authUserID" = ${authUserID}::uuid
          FOR UPDATE
        `;
        if (users.length !== 1) throw new UploadError("User profile not found", 409);
        const userID = users[0].userID;
        const saved = [];

        for (const [index, songRun] of songRuns.entries()) {
          songRunIndex = index;
          operation = "insert Session";
          const session = songRun.session;
          const existing = await sql`
            SELECT s."sessionID", s."totalNotesSpawned", s."totalNotesPressed", s."offnoteHits",
              (SELECT COUNT(*)::integer FROM public."ShortPress" p
                WHERE p."sessionID" = s."sessionID" AND p."userID" = s."userID") AS short_count,
              (SELECT COUNT(*)::integer FROM public."LongPress" p
                WHERE p."sessionID" = s."sessionID" AND p."userID" = s."userID") AS long_count
            FROM public."Session" s
            WHERE s."userID" = ${userID} AND s.client_session_id = ${session.client_session_id}::uuid
          `;
          if (existing.length) {
            if (existing[0].short_count !== songRun.short_presses.length ||
              existing[0].long_count !== songRun.long_presses.length ||
              existing[0].totalNotesSpawned !== session.total_notes_spawned ||
              existing[0].totalNotesPressed !== session.total_notes_pressed ||
              existing[0].offnoteHits !== session.offnote_hits) {
              throw new UploadError("This session was already saved with different counts", 409);
            }
            saved.push({song_run_index: index, session_id: existing[0].sessionID,
              short_press_count: existing[0].short_count, long_press_count: existing[0].long_count});
            continue;
          }
          operation = "resolve active playlist";
          const playlists = await sql<{ playlistID: number }[]>`
            SELECT "playlistID" FROM public."Playlist"
            WHERE "userID" = ${userID} AND is_active = true
            FOR SHARE
          `;
          if (playlists.length !== 1) {
            throw new UploadError(`Exactly one active playlist is required, found ${playlists.length}`, 409);
          }
          const playlistID = playlists[0].playlistID;
          const [inserted] = await sql<{ sessionID: number }[]>`
            INSERT INTO public."Session" (
              "userID", "playlistID", datetime, "speedLevel", "strengthLevel",
              "completionPercentage", "totalNotesSpawned", client_session_id, "totalNotesPressed", "offnoteHits"
            ) VALUES (
              ${userID}, ${playlistID}, ${session.datetime}::timestamptz,
              ${session.speed_level}, ${session.strength_level},
              NULL, ${session.total_notes_spawned}, ${session.client_session_id}::uuid, ${session.total_notes_pressed}, ${session.offnote_hits}
            ) RETURNING "sessionID"
          `;
          const sessionID = inserted.sessionID;

          // Select only supported fields; never spread client objects into rows.
          if (songRun.short_presses.length > 0) {
            operation = "insert ShortPress";
            await sql`
              INSERT INTO public."ShortPress" (
                "sessionID", "userID", "songID", accuracy, lane, "startTime"
              )
              SELECT ${sessionID}, ${userID}, p.song_id, p.accuracy, p.lane,
                ${session.datetime}::timestamptz + p.start_time * interval '1 second'
              FROM jsonb_to_recordset(${sql.json(songRun.short_presses)}::jsonb)
                AS p(song_id integer, accuracy numeric, lane integer, start_time double precision)
            `;
          }
          if (songRun.long_presses.length > 0) {
            operation = "insert LongPress";
            await sql`
              INSERT INTO public."LongPress" (
                "sessionID", "userID", "songID", duration, "maxForce", "avgForce",
                "secondsSustainedAboveTargetForce", lane, "startTime"
              )
              SELECT ${sessionID}, ${userID}, p.song_id, p.duration, p.max_force, p.avg_force,
                p.seconds_sustained_above_target_force, p.lane,
                ${session.datetime}::timestamptz + p.start_time * interval '1 second'
              FROM jsonb_to_recordset(${sql.json(songRun.long_presses)}::jsonb)
                AS p(song_id integer, duration numeric, max_force numeric, avg_force numeric,
                  seconds_sustained_above_target_force numeric,
                  lane integer, start_time double precision)
            `;
          }
          operation = "apply dynamic difficulty";
          await sql`SELECT public.apply_dynamic_difficulty(${sessionID}, ${userID})`;
          saved.push({
            song_run_index: index,
            session_id: sessionID,
            short_press_count: songRun.short_presses.length,
            long_press_count: songRun.long_presses.length,
          });
        }
        operation = "commit batch";
        return saved;
      });
      return Response.json({ song_runs: results }, { status: 201 });
    } catch (error) {
      if (error instanceof UploadError) {
        return Response.json({ error: error.message }, { status: error.status });
      }
      if (error instanceof postgres.PostgresError &&
        ["22023", "22007", "22008", "22P02", "23503", "23514", "22003"].includes(error.code)) {
        return Response.json({ error: "Invalid session measurements or song references" }, { status: 400 });
      }
      console.error("Analytics upload failed", {
        operation,
        song_run_index: songRunIndex,
        message: error instanceof Error ? error.message : String(error),
        code: error instanceof postgres.PostgresError ? error.code : undefined,
      });
      return Response.json({ error: "Analytics upload failed" }, { status: 500 });
    }
  }),
};
