// Temporary, in-memory data for the static UI milestone. No Supabase writes.
export function createPlaylistFixtures(scenario = 'default') {
  const songs = [
    [1, 'Faint', 'Linkin Park', 'Meteora', 2003],
    [2, 'Mimi’s Delivery Service', 'Good Kid', 'Good Kid 3', 2023],
    [3, 'Baile Inolvidable', 'Bad Bunny', 'DeBÍ TiRAR MáS FOToS', 2025],
    [4, 'First Light', null, null, null],
    [5, 'Atlas', 'Good Kid', 'Good Kid', 2018],
    [6, 'Bubbly', 'Good Kid', 'Good Kid 3', 2023],
    [7, 'Numb', 'Linkin Park', 'Meteora', 2003],
    [8, 'Clocks', 'Coldplay', 'A Rush of Blood to the Head', 2002],
    [9, 'Yellow', 'Coldplay', 'Parachutes', 2000],
    [10, 'Adventure of a Lifetime', 'Coldplay', 'A Head Full of Dreams', 2015],
  ].map(([songID, name, artist, album, year]) => ({ songID, name, artist, album, year }));
  const archivedSong = { songID: 11, name: 'Beyond the bank', artist: 'Sample artist', album: null, year: null };
  const playlists = scenario === 'empty' ? [] : [
    { playlistID: 17, is_active: scenario !== 'no-active', deleted_at: null, songs: [songs[0], songs[1], archivedSong] },
    { playlistID: 23, is_active: false, deleted_at: null, songs: songs.slice(6, 9) },
  ];
  if (scenario === 'limit') {
    playlists.push(...[24, 25].map(playlistID => ({ playlistID, is_active: false, deleted_at: null, songs: songs.slice(0, 3) })));
  }
  return { songs: scenario === 'empty-bank' ? [] : songs, playlists };
}

// This adapter is imported only by the development preview. The live UI uses
// playlist-data.js; both adapters expose the same read/mutation contract.
export function createFixtureData(profile, scenario = 'default') {
  const data = createPlaylistFixtures(scenario);
  let nextID = 26;
  let failList = scenario === 'playlist-error';
  let failSongs = scenario === 'error';
  return {
    preview: true,
    async loadSettings() {
      if (scenario === 'playlist-loading') return new Promise(() => {});
      if (failList) { failList = false; throw new Error('Unable to load playlists. Please try again.'); }
      return structuredClone({ profile, playlists: data.playlists.filter(p => !p.deleted_at) });
    },
    async loadSongs() {
      if (scenario === 'loading') return new Promise(() => {});
      if (failSongs) { failSongs = false; throw new Error('Unable to load songs. Please try again.'); }
      return structuredClone(data.songs);
    },
    async mutate(body) {
      if (scenario === `${body.action === 'save_settings' ? 'save' : body.action}-error`) {
        throw new Error(`Unable to ${body.action === 'save_settings' ? 'save changes' : `${body.action} playlist`}. Please try again.`);
      }
      const visible = data.playlists.filter(p => !p.deleted_at);
      if (body.action === 'create') {
        if (visible.length >= 4) throw Object.assign(new Error('Maximum number of playlists reached'), { code: 'PLAYLIST_LIMIT_REACHED' });
        const playlist = { playlistID: nextID++, is_active: visible.length === 0, deleted_at: null, songs: data.songs.filter(s => body.song_ids.includes(s.songID)) };
        data.playlists.push(playlist);
        return { playlist_id: playlist.playlistID, is_active: playlist.is_active, song_ids: body.song_ids };
      }
      if (body.action === 'save_settings') {
        profile.name = body.name;
        if (body.active_playlist_id !== undefined) visible.forEach(p => { p.is_active = p.playlistID === body.active_playlist_id; });
        return { name: profile.name, active_playlist_id: visible.find(p => p.is_active)?.playlistID ?? null };
      }
      const playlist = visible.find(p => p.playlistID === body.playlist_id);
      playlist.deleted_at = new Date().toISOString(); playlist.is_active = false;
      return { playlist_id: playlist.playlistID, deleted_at: playlist.deleted_at };
    },
  };
}
