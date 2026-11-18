// Opt-in integration test. Run only against a disposable, migrated local database.
import assert from "node:assert/strict";
import postgres from "npm:postgres@3.4.7";
import { executeAction, parseAction, PlaylistError } from "./actions.ts";

const databaseURL = Deno.env.get("MANAGE_PLAYLISTS_TEST_DB_URL");

Deno.test({
  name:
    "playlist transactions: concurrency, ownership, settings, and history preservation",
  ignore: !databaseURL,
  async fn() {
    const database = postgres(databaseURL!, { max: 4, prepare: false });
    const authIDs = [crypto.randomUUID(), crypto.randomUUID()];
    const songIDs: number[] = [];
    const userIDs: number[] = [];
    const run = (authID: string, body: unknown) =>
      executeAction(database, authID, parseAction(body));
    const expectError = async (
      authID: string,
      body: unknown,
      code: string,
      status: number,
    ) => {
      await assert.rejects(
        () => run(authID, body),
        (error: unknown) =>
          error instanceof PlaylistError && error.code === code &&
          error.status === status,
      );
    };
    const playlists = (userID: number) =>
      database`
      SELECT * FROM public."Playlist" WHERE "userID" = ${userID} AND deleted_at IS NULL
    `;

    try {
      for (const id of authIDs) {
        await database`
          INSERT INTO auth.users (id, email, raw_user_meta_data)
          VALUES (${id}::uuid, ${`playlist-test-${id}@example.com`}, '{"name":"Playlist test"}'::jsonb)
        `;
        const [user] = await database`
          SELECT "userID" FROM public."User" WHERE "authUserID" = ${id}::uuid
        `;
        userIDs.push(user.userID);
      }
      for (let index = 0; index < 5; index++) {
        const [song] = await database`
          INSERT INTO public."Song" (name) VALUES (${`Playlist test ${
          authIDs[0]
        } ${index}`})
          RETURNING "songID"
        `;
        songIDs.push(song.songID);
      }
      const create = { action: "create", song_ids: songIDs.slice(0, 3) };
      await expectError(crypto.randomUUID(), create, "PROFILE_NOT_FOUND", 409);
      await expectError(
        authIDs[0],
        { ...create, song_ids: [songIDs[0], songIDs[1], 2147483647] },
        "INVALID_SONG_SELECTION",
        400,
      );
      assert.equal((await playlists(userIDs[0])).length, 0);

      // Force failure after all SQL writes but before commit to exercise rollback.
      const abortBeforeCommit = new Proxy(database, {
        get(target, property) {
          if (property === "begin") {
            return (
              options: string,
              callback: (sql: postgres.TransactionSql) => Promise<unknown>,
            ) =>
              target.begin(options, async (sql) => {
                await callback(sql);
                throw new Error("TEST_ROLLBACK");
              });
          }
          return Reflect.get(target, property);
        },
      });
      await assert.rejects(
        () => executeAction(abortBeforeCommit, authIDs[0], parseAction(create)),
        /TEST_ROLLBACK/,
      );
      assert.equal((await playlists(userIDs[0])).length, 0);
      assert.equal(
        (await database`SELECT * FROM public."PlaylistSong" WHERE "userID" = ${
          userIDs[0]
        }`).length,
        0,
      );

      // Separate connections compete on the same User row; only the first is active.
      await Promise.all([run(authIDs[0], create), run(authIDs[0], create)]);
      let rows = await playlists(userIDs[0]);
      assert.equal(rows.length, 2);
      assert.equal(rows.filter((row) => row.is_active).length, 1);
      await run(authIDs[0], create);
      const competing = await Promise.allSettled([
        run(authIDs[0], create),
        run(authIDs[0], create),
      ]);
      assert.equal(
        competing.filter((result) => result.status === "fulfilled").length,
        1,
      );
      const rejected = competing.find((result) =>
        result.status === "rejected"
      ) as PromiseRejectedResult;
      assert.equal(rejected.reason.code, "PLAYLIST_LIMIT_REACHED");
      assert.equal(rejected.reason.status, 409);
      rows = await playlists(userIDs[0]);
      assert.equal(rows.length, 4);
      const memberships = await database`
        SELECT "playlistID", count(*)::integer AS count FROM public."PlaylistSong"
        WHERE "userID" = ${userIDs[0]} GROUP BY "playlistID"
      `;
      assert.equal(memberships.length, 4);
      assert.ok(memberships.every((row) => row.count === 3));

      const target = rows.find((row) => !row.is_active)!;
      await run(authIDs[0], {
        action: "save_settings",
        name: "  Renamed player  ",
        active_playlist_id: target.playlistID,
      });
      assert.deepEqual(
        await run(authIDs[0], { action: "save_settings", name: "Name only" }),
        {
          name: "Name only",
          active_playlist_id: target.playlistID,
        },
      );
      const [profile] =
        await database`SELECT name FROM public."User" WHERE "userID" = ${
          userIDs[0]
        }`;
      assert.equal(profile.name, "Name only");

      const previousActiveID = target.playlistID;
      const replacement = rows.find((row) =>
        row.playlistID !== previousActiveID
      )!;
      await assert.rejects(
        () =>
          executeAction(
            abortBeforeCommit,
            authIDs[0],
            parseAction({
              action: "save_settings",
              name: "Must roll back",
              active_playlist_id: replacement.playlistID,
            }),
          ),
        /TEST_ROLLBACK/,
      );
      const [unchanged] =
        await database`SELECT name FROM public."User" WHERE "userID" = ${
          userIDs[0]
        }`;
      assert.equal(unchanged.name, "Name only");
      assert.equal(
        (await playlists(userIDs[0])).find((row) => row.is_active)?.playlistID,
        previousActiveID,
      );

      // Foreign and nonexistent targets return identical status/code/messages.
      for (const playlistID of [target.playlistID, 2147483647]) {
        await expectError(
          authIDs[1],
          { action: "delete", playlist_id: playlistID },
          "PLAYLIST_NOT_FOUND",
          404,
        );
        await expectError(
          authIDs[1],
          {
            action: "save_settings",
            name: "Must not save",
            active_playlist_id: playlistID,
          },
          "PLAYLIST_NOT_FOUND",
          409,
        );
      }
      const [other] =
        await database`SELECT name FROM public."User" WHERE "userID" = ${
          userIDs[1]
        }`;
      assert.equal(other.name, "Playlist test");

      const [session] = await database`
        INSERT INTO public."Session" ("userID", "playlistID")
        VALUES (${userIDs[0]}, ${target.playlistID}) RETURNING "sessionID"
      `;
      await database`
        INSERT INTO public."ShortPress" ("sessionID", "userID", accuracy, lane, "startTime")
        VALUES (${session.sessionID}, ${userIDs[0]}, 75, 0, now())
      `;
      await database`
        INSERT INTO public."LongPress" ("sessionID", "userID", "avgForce", lane, "startTime")
        VALUES (${session.sessionID}, ${userIDs[0]}, 1.2, 0, now())
      `;
      const deleted = await run(authIDs[0], {
        action: "delete",
        playlist_id: target.playlistID,
      });
      assert.deepEqual(
        await run(authIDs[0], {
          action: "delete",
          playlist_id: target.playlistID,
        }),
        deleted,
      );
      assert.equal((await playlists(userIDs[0])).length, 3);
      assert.equal(
        (await playlists(userIDs[0])).filter((row) => row.is_active).length,
        0,
      );
      const [retained] = await database`
        SELECT
          (SELECT count(*)::integer FROM public."PlaylistSong" WHERE "userID" = ${
        userIDs[0]
      } AND "playlistID" = ${target.playlistID}) AS songs,
          (SELECT count(*)::integer FROM public."Session" WHERE "userID" = ${
        userIDs[0]
      }) AS sessions,
          (SELECT count(*)::integer FROM public."ShortPress" WHERE "userID" = ${
        userIDs[0]
      }) AS short_presses,
          (SELECT count(*)::integer FROM public."LongPress" WHERE "userID" = ${
        userIDs[0]
      }) AS long_presses
      `;
      assert.deepEqual(retained, {
        songs: 3,
        sessions: 1,
        short_presses: 1,
        long_presses: 1,
      });
      await expectError(
        authIDs[0],
        {
          action: "save_settings",
          name: "Must not save",
          active_playlist_id: target.playlistID,
        },
        "PLAYLIST_NOT_FOUND",
        409,
      );
      assert.deepEqual(
        await run(authIDs[0], {
          action: "save_settings",
          name: "Still no active",
        }),
        { name: "Still no active", active_playlist_id: null },
      );
      await run(authIDs[0], create); // A soft-deleted playlist frees a slot.
      rows = await playlists(userIDs[0]);
      assert.equal(rows.length, 4);
      assert.equal(rows.filter((row) => row.is_active).length, 0);
      assert.ok(rows.every((row) => row.playlistID !== target.playlistID));

      // Deleting a Song cascades memberships without deleting its playlists.
      await database`DELETE FROM public."Song" WHERE "songID" = ${songIDs[0]}`;
      const remaining =
        await database`SELECT * FROM public."PlaylistSong" WHERE "userID" = ${
          userIDs[0]
        } AND "songID" = ${songIDs[0]}`;
      assert.equal(remaining.length, 0);
      assert.equal((await playlists(userIDs[0])).length, 4);
    } finally {
      // Remove only this test's fixture users, their sessions, and its songs.
      // Session must go first because its playlist FK intentionally restricts deletion.
      try {
        for (const id of authIDs) {
          await database`DELETE FROM public."Session" WHERE "userID" IN (SELECT "userID" FROM public."User" WHERE "authUserID" = ${id}::uuid)`;
          await database`DELETE FROM auth.users WHERE id = ${id}::uuid`;
        }
        if (songIDs.length) {
          await database`DELETE FROM public."Song" WHERE "songID" = ANY(${
            database.array(songIDs)
          }::integer[])`;
        }
      } finally {
        await database.end();
      }
    }
  },
});
