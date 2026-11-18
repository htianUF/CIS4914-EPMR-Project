import type { Sql } from "npm:postgres@3.4.7";

export class PlaylistError extends Error {
  readonly code: string;
  readonly status: number;

  constructor(code: string, message: string, status: number) {
    super(message);
    this.code = code;
    this.status = status;
  }
}

export type PlaylistAction =
  | { action: "create"; song_ids: number[] }
  | { action: "save_settings"; name: string; active_playlist_id?: number }
  | { action: "delete"; playlist_id: number };

function isID(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) &&
    value > 0 && value <= 2147483647;
}

export function parseAction(body: unknown): PlaylistAction {
  if (!body || typeof body !== "object" || Array.isArray(body)) {
    throw new PlaylistError("INVALID_REQUEST", "Expected a JSON object.", 400);
  }
  const input = body as Record<string, unknown>;
  const allowedFields: Record<string, string[]> = {
    create: ["action", "song_ids"],
    save_settings: ["action", "name", "active_playlist_id"],
    delete: ["action", "playlist_id"],
  };
  if (
    typeof input.action !== "string" ||
    !Object.hasOwn(allowedFields, input.action)
  ) {
    throw new PlaylistError("INVALID_REQUEST", "Unknown playlist action.", 400);
  }
  if (
    Object.keys(input).some((key) =>
      !allowedFields[input.action as string].includes(key)
    )
  ) {
    throw new PlaylistError(
      "INVALID_REQUEST",
      "Unexpected request field.",
      400,
    );
  }

  switch (input.action) {
    case "create": {
      const ids = input.song_ids;
      if (
        !Array.isArray(ids) || ids.length < 3 || ids.length > 5 ||
        !ids.every(isID) || new Set(ids).size !== ids.length
      ) {
        throw new PlaylistError(
          "INVALID_SONG_SELECTION",
          "Select 3 to 5 distinct, available songs.",
          400,
        );
      }
      return { action: "create", song_ids: ids };
    }
    case "save_settings": {
      if (
        typeof input.name !== "string" || !input.name.trim() ||
        input.name.trim().length > 200
      ) {
        throw new PlaylistError(
          "INVALID_NAME",
          "Enter a name between 1 and 200 characters.",
          400,
        );
      }
      if (
        Object.hasOwn(input, "active_playlist_id") &&
        !isID(input.active_playlist_id)
      ) {
        throw new PlaylistError(
          "INVALID_REQUEST",
          "Choose a valid active playlist; it cannot be cleared manually.",
          400,
        );
      }
      return {
        action: "save_settings",
        name: input.name.trim(),
        ...(input.active_playlist_id !== undefined
          ? { active_playlist_id: input.active_playlist_id as number }
          : {}),
      };
    }
    case "delete":
      if (!isID(input.playlist_id)) {
        throw new PlaylistError(
          "INVALID_REQUEST",
          "Choose a valid playlist.",
          400,
        );
      }
      return { action: "delete", playlist_id: input.playlist_id };
  }
  throw new PlaylistError("INVALID_REQUEST", "Unknown playlist action.", 400);
}

export async function executeAction(
  database: Sql,
  authUserID: string,
  action: PlaylistAction,
) {
  return await database.begin("isolation level read committed", async (sql) => {
    const users = await sql<{ userID: number }[]>`
      SELECT "userID" FROM public."User"
      WHERE "authUserID" = ${authUserID}::uuid
      FOR UPDATE
    `;
    if (users.length !== 1) {
      throw new PlaylistError(
        "PROFILE_NOT_FOUND",
        "User profile not found.",
        409,
      );
    }
    const userID = users[0].userID;

    if (action.action === "create") {
      const [count] = await sql<{ count: number }[]>`
        SELECT count(*)::integer AS count FROM public."Playlist"
        WHERE "userID" = ${userID} AND deleted_at IS NULL
      `;
      if (count.count >= 4) {
        throw new PlaylistError(
          "PLAYLIST_LIMIT_REACHED",
          "Maximum number of playlists reached",
          409,
        );
      }
      // This is an aggressively defensive lock to ensure songs aren't deleted during an upload.
      const songIDs = sql.array(action.song_ids);
      const songs = await sql<{ songID: number }[]>`
        SELECT "songID" FROM public."Song"
        WHERE "songID" = ANY(${songIDs}::integer[])
        ORDER BY "songID"
        FOR KEY SHARE
      `;
      if (songs.length !== action.song_ids.length) {
        throw new PlaylistError(
          "INVALID_SONG_SELECTION",
          "Songs selected were not available.",
          400,
        );
      }
      const [playlist] = await sql<
        { playlist_id: number; user_id: number; is_active: boolean }[]
      >`
        INSERT INTO public."Playlist" ("userID", is_active)
        VALUES (${userID}, ${count.count === 0})
        RETURNING "playlistID" AS playlist_id, "userID" AS user_id, is_active
      `;
      await sql`
        INSERT INTO public."PlaylistSong" ("playlistID", "userID", "songID")
        SELECT ${playlist.playlist_id}, ${userID}, unnest(${songIDs}::integer[])
      `;
      return { ...playlist, song_ids: action.song_ids };
    }

    if (action.action === "save_settings") {
      if (action.active_playlist_id !== undefined) {
        const targets = await sql`
          SELECT "playlistID" FROM public."Playlist"
          WHERE "playlistID" = ${action.active_playlist_id} AND "userID" = ${userID}
            AND deleted_at IS NULL
          FOR UPDATE
        `;
        if (targets.length !== 1) {
          throw new PlaylistError(
            "PLAYLIST_NOT_FOUND",
            "Playlist is unavailable. Refresh and choose again.",
            409,
          );
        }
        // Separate statements avoid transient conflicts with the unique active index.
        await sql`
          UPDATE public."Playlist" SET is_active = false
          WHERE "userID" = ${userID} AND deleted_at IS NULL AND is_active = true
        `;
        await sql`
          UPDATE public."Playlist" SET is_active = true
          WHERE "playlistID" = ${action.active_playlist_id} AND "userID" = ${userID}
            AND deleted_at IS NULL
        `;
      }
      await sql`
        UPDATE public."User" SET name = ${action.name}
        WHERE "userID" = ${userID} AND "authUserID" = ${authUserID}::uuid
      `;
      const active = await sql<{ playlistID: number }[]>`
        SELECT "playlistID" FROM public."Playlist"
        WHERE "userID" = ${userID} AND deleted_at IS NULL AND is_active = true
      `;
      return {
        name: action.name,
        active_playlist_id: active[0]?.playlistID ?? null,
      };
    }

    const deleted = await sql<{ playlist_id: number; deleted_at: Date }[]>`
      UPDATE public."Playlist"
      SET deleted_at = COALESCE(deleted_at, now()), is_active = false
      WHERE "playlistID" = ${action.playlist_id} AND "userID" = ${userID}
      RETURNING "playlistID" AS playlist_id, deleted_at
    `;
    if (deleted.length !== 1) {
      throw new PlaylistError("PLAYLIST_NOT_FOUND", "Playlist not found.", 404);
    }
    return deleted[0];
  });
}
