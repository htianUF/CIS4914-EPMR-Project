-- WARNING: This schema is for context only and is not meant to be run.
--basic rls policies restricting users select access to their own profile

CREATE POLICY "Users can view their own profile"
ON public."User"
FOR SELECT
TO authenticated
USING (
  "authUserID" = (SELECT auth.uid())
);

CREATE POLICY "Authenticated users can view songs"
ON public."Song"
FOR SELECT
TO authenticated
USING (true);

CREATE POLICY "Users can view their own playlists"
ON public."Playlist"
FOR SELECT
TO authenticated
USING (
    "userID" = (
        SELECT u."userID"
        FROM public."User" AS u
        WHERE u."authUserID" = (SELECT auth.uid())
    )
);

CREATE POLICY "Users can view their own playlist songs"
ON public."PlaylistSong"
FOR SELECT
TO authenticated
USING (
    "userID" = (
        SELECT u."userID"
        FROM public."User" AS u
        WHERE u."authUserID" = (SELECT auth.uid())
    )
);