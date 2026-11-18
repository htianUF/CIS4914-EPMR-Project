import assert from "node:assert/strict";

Deno.test("real auth wrapper handles CORS preflight and rejects missing/invalid JWTs", async () => {
  const env = {
    SUPABASE_URL: "http://127.0.0.1:54321",
    SUPABASE_PUBLISHABLE_KEY: "sb_publishable_fixture_key",
  };
  const saved = new Map(
    Object.keys(env).map((key) => [key, Deno.env.get(key)]),
  );
  try {
    for (const [key, value] of Object.entries(env)) Deno.env.set(key, value);
    const { default: endpoint } = await import("./index.ts");
    const preflight = await endpoint.fetch(
      new Request("http://localhost/manage-playlists", {
        method: "OPTIONS",
        headers: {
          Origin: "http://localhost:5173",
          "Access-Control-Request-Method": "POST",
          "Access-Control-Request-Headers":
            "authorization, apikey, content-type, x-client-info",
        },
      }),
    );
    assert.equal(preflight.status, 204);
    assert.equal(preflight.headers.get("Access-Control-Allow-Origin"), "*");
    await preflight.arrayBuffer();
    for (const token of [null, "not-a-jwt"]) {
      const response = await endpoint.fetch(
        new Request("http://localhost/manage-playlists", {
          method: "POST",
          headers: {
            Origin: "http://localhost:5173",
            "Content-Type": "application/json",
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
          },
          body: JSON.stringify({ action: "create", song_ids: [1, 2, 3] }),
        }),
      );
      assert.equal(response.status, 401);
      assert.equal(response.headers.get("Access-Control-Allow-Origin"), "*");
      await response.arrayBuffer();
    }
  } finally {
    for (const [key, value] of saved) {
      if (value === undefined) Deno.env.delete(key);
      else Deno.env.set(key, value);
    }
  }
});
