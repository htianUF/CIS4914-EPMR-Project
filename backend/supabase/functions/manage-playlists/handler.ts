import { parseAction, PlaylistError } from "./actions.ts";
import type { PlaylistAction } from "./actions.ts";

type Execute = (authUserID: string, action: PlaylistAction) => Promise<unknown>;

// Called only after withSupabase has verified the request's user JWT.
export async function handleAuthenticatedRequest(
  req: Request,
  authUserID: string | undefined,
  execute: Execute,
) {
  if (req.method !== "POST") {
    return Response.json({ code: "METHOD_NOT_ALLOWED", error: "Use POST." }, {
      status: 405,
      headers: { Allow: "POST" },
    });
  }
  if (!authUserID) {
    return Response.json({
      code: "UNAUTHENTICATED",
      error: "Authentication required.",
    }, { status: 401 });
  }

  try {
    let body: unknown;
    try {
      body = await req.json();
    } catch {
      throw new PlaylistError("INVALID_REQUEST", "Invalid JSON.", 400);
    }
    const action = parseAction(body);
    const result = await execute(authUserID, action);
    // execute resolves only after the transaction has committed.
    return Response.json(result, {
      status: action.action === "create" ? 201 : 200,
    });
  } catch (error) {
    if (error instanceof PlaylistError) {
      return Response.json({ code: error.code, error: error.message }, {
        status: error.status,
      });
    }
    // Avoid logging connection URLs, request bodies, or SQL parameters.
    console.error("Playlist operation failed", {
      code: error && typeof error === "object" && "code" in error
        ? String(error.code)
        : "UNKNOWN",
    });
    return Response.json({
      code: "INTERNAL_ERROR",
      error: "Unable to complete the playlist operation.",
    }, { status: 500 });
  }
}
