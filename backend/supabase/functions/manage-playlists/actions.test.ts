import assert from "node:assert/strict";
import { test } from "node:test";
import { parseAction, PlaylistError } from "./actions.ts";
import { handleAuthenticatedRequest } from "./handler.ts";

function rejects(body: unknown, code: string) {
  assert.throws(
    () => parseAction(body),
    (error: unknown) =>
      error instanceof PlaylistError && error.code === code &&
      error.status === 400,
  );
}

const request = (body: unknown) =>
  new Request("http://localhost/manage-playlists", {
    method: "POST",
    body: JSON.stringify(body),
    headers: { "Content-Type": "application/json" },
  });

test("creation accepts three to five distinct PostgreSQL integer IDs only", () => {
  for (const ids of [[1, 2, 3], [1, 2, 3, 4], [1, 2, 3, 4, 5]]) {
    assert.deepEqual(parseAction({ action: "create", song_ids: ids }), {
      action: "create",
      song_ids: ids,
    });
  }
  for (
    const ids of [
      null,
      [],
      [1],
      [1, 2],
      [1, 2, 3, 4, 5, 6],
      [1, 1, 2],
      [1, null, 3],
      [1, "2", 3],
      [0, 2, 3],
      [-1, 2, 3],
      [1.5, 2, 3],
      [2147483648, 2, 3],
    ]
  ) {
    rejects({ action: "create", song_ids: ids }, "INVALID_SONG_SELECTION");
  }
});

test("settings trim the name, allow name-only saves, and reject manually clearing active state", () => {
  assert.deepEqual(parseAction({ action: "save_settings", name: "  Jeff  " }), {
    action: "save_settings",
    name: "Jeff",
  });
  assert.deepEqual(
    parseAction({
      action: "save_settings",
      name: "Jeff",
      active_playlist_id: 17,
    }),
    { action: "save_settings", name: "Jeff", active_playlist_id: 17 },
  );
  for (const name of [undefined, null, 123, "", "   ", "x".repeat(201)]) {
    rejects({ action: "save_settings", name }, "INVALID_NAME");
  }
  assert.equal(
    parseAction({ action: "save_settings", name: "x".repeat(200) }).action,
    "save_settings",
  );
  for (const id of [null, 0, -1, "17", 1.2]) {
    rejects(
      { action: "save_settings", name: "Jeff", active_playlist_id: id },
      "INVALID_REQUEST",
    );
  }
});

test("caller-supplied ownership and unexpected fields are rejected", () => {
  for (
    const body of [
      null,
      [],
      true,
      {},
      { action: "__proto__" },
      { action: "toString" },
      { action: "other" },
      { action: "create", song_ids: [1, 2, 3], user_id: 99 },
      { action: "delete", playlist_id: 17, userID: 99 },
      { action: "save_settings", name: "Jeff", strength_level: 999 },
    ]
  ) rejects(body, "INVALID_REQUEST");
  assert.deepEqual(parseAction({ action: "delete", playlist_id: 17 }), {
    action: "delete",
    playlist_id: 17,
  });
  rejects({ action: "delete", playlist_id: null }, "INVALID_REQUEST");
});

test("missing authenticated identity, invalid JSON, and unsupported methods never execute writes", async () => {
  const never = () => {
    throw new Error("Must not execute");
  };
  const unauthenticated = await handleAuthenticatedRequest(
    request({ action: "delete", playlist_id: 17 }),
    undefined,
    never,
  );
  assert.equal(unauthenticated.status, 401);
  const malformed = await handleAuthenticatedRequest(
    new Request("http://localhost", { method: "POST", body: "{" }),
    "verified-user",
    never,
  );
  assert.equal(malformed.status, 400);
  const invalid = await handleAuthenticatedRequest(
    request({ action: "create", song_ids: [1] }),
    "verified-user",
    never,
  );
  assert.equal(invalid.status, 400);
  const method = await handleAuthenticatedRequest(
    new Request("http://localhost"),
    "verified-user",
    never,
  );
  assert.equal(method.status, 405);
  assert.equal(method.headers.get("Allow"), "POST");
});

test("handler passes verified ownership and returns committed create/settings/delete results", async () => {
  const cases = [
    [{ action: "create", song_ids: [1, 2, 3] }, {
      playlist_id: 17,
      user_id: 8,
      is_active: true,
      song_ids: [1, 2, 3],
    }, 201],
    [{ action: "save_settings", name: "  Jeff  " }, {
      name: "Jeff",
      active_playlist_id: null,
    }, 200],
    [{ action: "delete", playlist_id: 17 }, {
      playlist_id: 17,
      deleted_at: "2026-11-18T00:00:00Z",
    }, 200],
  ] as const;
  for (const [body, result, status] of cases) {
    const response = await handleAuthenticatedRequest(
      request(body),
      "verified-user",
      async (id, action) => {
        assert.equal(id, "verified-user");
        assert.deepEqual(action, parseAction(body));
        return result;
      },
    );
    assert.equal(response.status, status);
    assert.deepEqual(await response.json(), result);
  }
});

test("quota and stale-target errors retain stable codes; unexpected errors never expose SQL details", async () => {
  const conflict = await handleAuthenticatedRequest(
    request({ action: "create", song_ids: [1, 2, 3] }),
    "verified-user",
    async () => {
      throw new PlaylistError(
        "PLAYLIST_LIMIT_REACHED",
        "Maximum number of playlists reached",
        409,
      );
    },
  );
  assert.equal(conflict.status, 409);
  assert.deepEqual(await conflict.json(), {
    code: "PLAYLIST_LIMIT_REACHED",
    error: "Maximum number of playlists reached",
  });
  const failure = await handleAuthenticatedRequest(
    request({ action: "delete", playlist_id: 17 }),
    "verified-user",
    async () => {
      throw new Error("SQL query and secret database credentials");
    },
  );
  assert.equal(failure.status, 500);
  assert.deepEqual(await failure.json(), {
    code: "INTERNAL_ERROR",
    error: "Unable to complete the playlist operation.",
  });
});
