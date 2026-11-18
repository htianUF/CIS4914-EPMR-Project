import "@supabase/functions-js/edge-runtime.d.ts";
import { withSupabase } from "@supabase/server";
import postgres from "npm:postgres@3.4.7";
import { executeAction } from "./actions.ts";
import { handleAuthenticatedRequest } from "./handler.ts";

let database: ReturnType<typeof postgres> | undefined;

function getDatabase() {
  const url = Deno.env.get("SUPABASE_DB_URL");
  if (!url) throw new Error("SUPABASE_DB_URL is not configured");
  database ??= postgres(url, { max: 1, prepare: false });
  return database;
}

export default {
  // Verifies JWTs and supplies CORS headers, including unauthenticated OPTIONS.
  // The direct database connection may bypass RLS; actions enforce ownership.
  fetch: withSupabase(
    { auth: "user" },
    (req, ctx) =>
      handleAuthenticatedRequest(
        req,
        ctx.jwtClaims?.sub,
        (authUserID, action) =>
          executeAction(getDatabase(), authUserID, action),
      ),
  ),
};
