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
