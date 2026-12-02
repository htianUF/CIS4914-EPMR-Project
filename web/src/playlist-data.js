import { FunctionsHttpError } from '@supabase/supabase-js';

export class PlaylistRequestError extends Error {
  constructor(message, { code, status, ambiguous = false } = {}) {
    super(message);
    this.code = code;
    this.status = status;
    this.ambiguous = ambiguous;
  }
}

const messages = {
  PLAYLIST_LIMIT_REACHED: 'Maximum number of playlists reached',
  INVALID_SONG_SELECTION: 'Some selected songs are unavailable. Review your selection.',
  PLAYLIST_NOT_FOUND: 'Playlist is unavailable. Refresh and choose again.',
  INVALID_NAME: 'Enter a name between 1 and 200 characters.',
  PROFILE_NOT_FOUND: 'No profile is linked to this account. Please contact your project administrator.',
  INVALID_REQUEST: 'Unable to submit these changes. Refresh and try again.',
};

function readError(error, status) {
  return new PlaylistRequestError(status === 401 || error.code === 'PGRST301'
    ? 'Your session has expired. Sign in again.'
    : 'Unable to load your data. Please try again.');
}

export function createPlaylistData(client, authUserID, userID) {
  return {
    preview: false,
    async loadSettings(signal) {
      const [profile, playlists] = await Promise.all([
        client.from('User').select('userID,name,speed_level,strength_level')
          .eq('authUserID', authUserID).abortSignal(signal).maybeSingle(),
        client.from('Playlist')
          .select('playlistID,userID,is_active,created_at,deleted_at,PlaylistSong(songID,Song(songID,name,artist,album,year))')
          .eq('userID', userID).is('deleted_at', null)
          .order('created_at').order('playlistID').abortSignal(signal),
      ]);
      if (profile.error) throw readError(profile.error, profile.status);
      if (playlists.error) throw readError(playlists.error, playlists.status);
      if (!profile.data) throw new PlaylistRequestError(messages.PROFILE_NOT_FOUND);
      return {
        profile: profile.data,
        playlists: playlists.data.map(({ PlaylistSong, ...playlist }) => ({
          ...playlist,
          songs: (PlaylistSong ?? []).map(membership => membership.Song).filter(Boolean),
        })),
      };
    },
    async loadSongs(signal) {
      const { data, error, status } = await client.from('Song')
        .select('songID,name,artist,album,year').limit(50).abortSignal(signal);
      if (error) throw readError(error, status);
      return data;
    },
    async mutate(body, signal) {
      const { data, error } = await client.functions.invoke('manage-playlists', {
        body, signal, timeout: 15000,
      });
      if (!error) return data;
      if (error instanceof FunctionsHttpError) {
        const status = error.context.status;
        const response = await error.context.json().catch(() => ({}));
        if (status === 401) {
          throw new PlaylistRequestError('Your session has expired. Sign in again.', { status });
        }
        if (status < 500) {
          throw new PlaylistRequestError(messages[response.code] ?? 'Unable to complete this action. Please try again.', {
            code: response.code, status,
          });
        }
      }
      // A timeout, relay failure, or lost response may follow a committed write.
      throw new PlaylistRequestError("We couldn't confirm the result. Refresh before trying again.", { ambiguous: true });
    },
  };
}
