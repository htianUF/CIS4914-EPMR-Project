import "@supabase/functions-js/edge-runtime.d.ts";
import { withSupabase } from "@supabase/server";
import postgres from "npm:postgres@3.4.7";
import { isInteger, isObject } from "../upload-analytics/validation.ts";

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
        status: 405, headers: { Allow: "POST" },
      });
    }
    let body: unknown;
    try {
      body = await req.json();
    } catch {
      return Response.json({ error: "Invalid JSON" }, { status: 400 });
    }
    if (!isObject(body) || !isInteger(body.session_id, 1)) {
      return Response.json({ error: "A positive integer session_id is required" }, { status: 400 });
    }
    const authUserID = ctx.jwtClaims?.sub;
    if (!authUserID) {
      return Response.json({ error: "Authentication required" }, { status: 401 });
    }
    try {
      const sql = getDatabase();
      const users = await sql<{ userID: number }[]>`
        SELECT "userID" FROM public."User" WHERE "authUserID" = ${authUserID}::uuid
      `;
      if (users.length !== 1) {
        return Response.json({ error: "Profile missing" }, { status: 409 });
      }
      const sessions = await sql`
        SELECT 1 FROM public."Session"
        WHERE "sessionID" = ${body.session_id} AND "userID" = ${users[0].userID}
      `;
      if (!sessions.length) {
        return Response.json({ error: "Session not found" }, { status: 404 });
      }
      // The same SQL function runs inside upload's transaction. It derives the
      // score from persisted measurements and applies it at most once.
      await sql`SELECT public.apply_dynamic_difficulty(${body.session_id}, ${users[0].userID})`;
      return Response.json({ session_id: body.session_id });
    } catch (error) {
      if (error instanceof postgres.PostgresError) {
        if (error.code === "22023") {
          return Response.json({ error: "Session measurements are incomplete or inconsistent" }, { status: 409 });
        }
        if (error.code === "P0002") {
          return Response.json({ error: "Session or profile no longer exists" }, { status: 404 });
        }
      }
      console.error("Dynamic difficulty update failed", {
        message: error instanceof Error ? error.message : String(error),
        code: error instanceof postgres.PostgresError ? error.code : undefined,
      });
      return Response.json({ error: "Dynamic difficulty update failed" }, { status: 500 });
    }
  }),
};
