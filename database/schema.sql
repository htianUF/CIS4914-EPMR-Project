-- WARNING: This schema is for context only and is not meant to be run.
-- Table order and constraints may not be valid for execution.

CREATE TABLE public.Physician (
  physicianID integer GENERATED ALWAYS AS IDENTITY NOT NULL,
  name text NOT NULL,
  email text NOT NULL,
  created_at timestamp with time zone NOT NULL DEFAULT now(),
  CONSTRAINT Physician_pkey PRIMARY KEY (physicianID)
);
CREATE TABLE public.User (
  userID integer GENERATED ALWAYS AS IDENTITY NOT NULL,
  physicianID integer,
  name text NOT NULL,
  speed_level integer,
  strength_level integer,
  email text NOT NULL,
  repertoire text,
  created_at timestamp with time zone NOT NULL DEFAULT now(),
  authUserID uuid UNIQUE,
  CONSTRAINT User_pkey PRIMARY KEY (userID),
  CONSTRAINT User_physicianID_fkey FOREIGN KEY (physicianID) REFERENCES public.Physician(physicianID),
  CONSTRAINT User_authUserID_fkey FOREIGN KEY (authUserID) REFERENCES auth.users(id)
);
CREATE TABLE public.Song (
  songID integer GENERATED ALWAYS AS IDENTITY NOT NULL,
  name text NOT NULL,
  artist text,
  album text,
  genre text,
  year integer,
  length integer,
  notes_chart text,
  song_ini text,
  song_ogg text,
  CONSTRAINT Song_pkey PRIMARY KEY (songID)
);
CREATE TABLE public.Playlist (
  playlistID integer NOT NULL,
  userID integer NOT NULL,
  is_active boolean NOT NULL DEFAULT false,
  total_runtime integer,
  created_at timestamp with time zone NOT NULL DEFAULT now(),
  CONSTRAINT Playlist_pkey PRIMARY KEY (playlistID, userID),
  CONSTRAINT Playlist_userID_fkey FOREIGN KEY (userID) REFERENCES public.User(userID)
);
CREATE TABLE public.PlaylistSong (
  playlistID integer NOT NULL,
  userID integer NOT NULL,
  songID integer NOT NULL,
  CONSTRAINT PlaylistSong_pkey PRIMARY KEY (playlistID, userID, songID),
  CONSTRAINT PlaylistSong_playlist_fkey FOREIGN KEY (playlistID) REFERENCES public.Playlist(playlistID),
  CONSTRAINT PlaylistSong_playlist_fkey FOREIGN KEY (userID) REFERENCES public.Playlist(userID),
  CONSTRAINT PlaylistSong_songID_fkey FOREIGN KEY (songID) REFERENCES public.Song(songID)
);


ALTER TABLE public."Physician" ENABLE ROW LEVEL SECURITY;
ALTER TABLE public."User" ENABLE ROW LEVEL SECURITY;
ALTER TABLE public."Song" ENABLE ROW LEVEL SECURITY;
ALTER TABLE public."Playlist" ENABLE ROW LEVEL SECURITY;
ALTER TABLE public."PlaylistSong" ENABLE ROW LEVEL SECURITY;