# Database Documentation

## Overview

The EPMR project uses **Supabase** as its hosted PostgresSQL database and authentication provider. The database supports the Unity rehabilitation game and its companion app.

The database stores user profiles, rehabilitation difficulty levels, physician associations, songs, and playlists. Supabase Auth manages user authentication, while RLS helps restrict acces to data.

## Files

| Files | Description |
|---|---|
| `schema.sql` | Defines the database tables, columns, primary keys, foreign keys, and RLS enablement. |
| `policies.sql` | Defines RLS policies that control which users can access database records. |
| `functions.sql` | Defines database functions and triggers, including automatic profile creation during signup and saving the initial assessment. |

## Database Tables

- **`Physician`** - Stores physician information.
- **`User`** - Stores user profile information, authentication linkage, and rehabilitation difficulty levels.
- **`Song`** - Stores song metadata and references to song-related files.
- **`Playlist`** - Stores playlists associated with users, including active status and total runtime.
- **`PlaylistSong`** - Connects songs to playlists.

The `User` table links to Supabase Auth through `authUserID`. The `PlaylistSong` table connects playlists and songs through foreign keys.

## Authentication and Functions

Supabase Auth handles account registration and sign-in.

The database includes:

- `handle_new_user()` - Creates a profile in `public."User"` when a new Supabase Auth account is created.
- `on_auth_user_created` - Trigger that calls `handle_new_user()` after an Auth account is inserted.
- `save_initial_assessment()` - Saves a user's initial speed and strength levels.

## Security

Row Level Security (RLS) is enabled on the public tables. Policies determine which authenticated users can read records. The current setup includes policies for users to read their own profiles and playlists, and for authenticated users to read song data.

Physician access and additional insert, update, and delete permissions may require further configuration as the project develops.

## Maintenance

**Important:** These SQL files document the existing database setup. They are not intended to be run against the already-configured project as a single setup script.
