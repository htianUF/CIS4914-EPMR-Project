BEGIN;

ALTER POLICY "Users can view their own playlists"
ON public."Playlist"
USING (
  deleted_at IS NULL
  AND "userID" = (
    SELECT u."userID" FROM public."User" AS u
    WHERE u."authUserID" = (SELECT auth.uid())
  )
);

-- Keep memberships for history, but expose them only through a visible parent.
-- Match both parts of the composite playlist key.
ALTER POLICY "Users can view their own playlist songs"
ON public."PlaylistSong"
USING (
  EXISTS (
    SELECT 1 FROM public."Playlist" AS p
    JOIN public."User" AS u ON u."userID" = p."userID"
    WHERE p."playlistID" = "PlaylistSong"."playlistID"
      AND p."userID" = "PlaylistSong"."userID"
      AND p.deleted_at IS NULL
      AND u."authUserID" = (SELECT auth.uid())
  )
);

COMMIT;
