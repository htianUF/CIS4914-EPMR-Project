import { test, expect } from '@playwright/test';

const user = { id: 'e8e4af78-5dfe-43ed-9eae-fbbec9c1f4c3', email: 'player@example.com', aud: 'authenticated', role: 'authenticated' };
const encode = value => Buffer.from(JSON.stringify(value)).toString('base64url');
const session = {
  access_token: `${encode({ alg: 'HS256', typ: 'JWT' })}.${encode({ sub: user.id, email: user.email, exp: 4102444800 })}.test-signature`,
  refresh_token: 'mock-refresh-token', token_type: 'bearer', expires_in: 3600, expires_at: 4102444800, user,
};

async function setup(page) {
  const server = {
    profile: { userID: 8, name: 'Jeff', speed_level: 2, strength_level: 3 },
    songs: Array.from({ length: 6 }, (_, i) => ({ songID: i + 1, name: `Song ${i + 1}`, artist: 'Demo band', album: 'Demo', year: 2026 })),
    playlists: [], writes: [], nextID: 26, listReads: 0, failList: false, analyticsError: false, onMutation: null,
  };
  server.playlists = [
    { playlistID: 17, userID: 8, is_active: true, deleted_at: null, created_at: '2026-11-15', songs: [...server.songs.slice(0, 2), { songID: 11, name: 'Outside the bank', artist: 'Another artist' }] },
    { playlistID: 23, userID: 8, is_active: false, deleted_at: null, created_at: '2026-11-16', songs: server.songs.slice(2, 5) },
  ];
  server.apply = body => {
    const visible = server.playlists.filter(p => !p.deleted_at);
    if (body.action === 'create') {
      if (visible.length >= 4) return { status: 409, json: { code: 'PLAYLIST_LIMIT_REACHED', error: 'Maximum number of playlists reached' } };
      const playlist = { playlistID: server.nextID++, userID: 8, is_active: visible.length === 0, deleted_at: null, created_at: '2026-11-18', songs: server.songs.filter(s => body.song_ids.includes(s.songID)) };
      server.playlists.push(playlist);
      return { status: 201, json: { playlist_id: playlist.playlistID, user_id: 8, is_active: playlist.is_active, song_ids: body.song_ids } };
    }
    if (body.action === 'save_settings') {
      if (body.active_playlist_id !== undefined) {
        if (!visible.some(p => p.playlistID === body.active_playlist_id)) return { status: 409, json: { code: 'PLAYLIST_NOT_FOUND', error: 'Unavailable' } };
        visible.forEach(p => { p.is_active = p.playlistID === body.active_playlist_id; });
      }
      server.profile.name = body.name;
      return { json: { name: body.name, active_playlist_id: visible.find(p => p.is_active)?.playlistID ?? null } };
    }
    const playlist = visible.find(p => p.playlistID === body.playlist_id);
    playlist.deleted_at = '2026-11-18T12:00:00Z'; playlist.is_active = false;
    return { json: { playlist_id: body.playlist_id, deleted_at: playlist.deleted_at } };
  };
  await page.route(/\/(auth|rest|functions)\/v1\//, async route => {
    const request = route.request(); const url = new URL(request.url());
    if (url.pathname === '/auth/v1/token') return route.fulfill({ json: session });
    if (url.pathname === '/auth/v1/logout') return route.fulfill({ status: 204 });
    expect(request.headers().authorization).toBe(`Bearer ${session.access_token}`);
    if (url.pathname === '/rest/v1/User') {
      expect(url.searchParams.get('authUserID')).toBe(`eq.${user.id}`);
      expect(url.searchParams.has('email')).toBe(false);
      return route.fulfill({ json: [server.profile] });
    }
    if (url.pathname === '/rest/v1/Session') return route.fulfill(server.analyticsError ? { status: 500, json: { message: 'Analytics unavailable' } } : { json: [] });
    if (url.pathname === '/rest/v1/Playlist') {
      server.listReads++;
      expect(url.searchParams.get('userID')).toBe('eq.8');
      expect(url.searchParams.get('deleted_at')).toBe('is.null');
      expect(url.searchParams.get('select')).toContain('PlaylistSong(songID,Song(');
      expect(url.searchParams.get('order')).toBe('created_at.asc,playlistID.asc');
      if (server.failList) { server.failList = false; return route.fulfill({ status: 403, json: { message: 'Not available' } }); }
      return route.fulfill({ json: server.playlists.filter(p => !p.deleted_at).map(({ songs, ...p }) => ({ ...p, PlaylistSong: songs.map(song => ({ songID: song.songID, Song: song })) })) });
    }
    if (url.pathname === '/rest/v1/Song') {
      expect(url.searchParams.get('select')).toBe('songID,name,artist,album,year');
      expect(url.searchParams.get('limit')).toBe('10');
      return route.fulfill({ json: server.songs });
    }
    if (url.pathname === '/functions/v1/manage-playlists') {
      const body = request.postDataJSON(); server.writes.push(body);
      expect(request.method()).toBe('POST');
      expect(body).not.toHaveProperty('user_id'); expect(body).not.toHaveProperty('userID');
      if (server.onMutation) return server.onMutation(route, body);
      return route.fulfill(server.apply(body));
    }
    throw new Error(`Unexpected request: ${url.pathname}`);
  });
  await page.goto('/');
  await page.getByLabel('Username', { exact: true }).fill(user.email);
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page.locator('#profile-name')).toHaveText('Jeff');
  return server;
}

async function settings(page) {
  await page.getByRole('link', { name: 'Settings', exact: true }).click();
  await expect(page.getByRole('textbox', { name: 'Name', exact: true })).toBeVisible();
  await expect(page.getByText('Refreshing playlists…')).toHaveCount(0);
}
async function builder(page) {
  await settings(page);
  await page.getByRole('button', { name: 'Manage playlists', exact: true }).click();
  await expect(page.getByRole('checkbox')).toHaveCount(6);
  await expect(page.getByText('Refreshing playlists…')).toHaveCount(0);
}
async function selectThree(page) {
  for (const i of [0, 1, 2]) await page.getByRole('checkbox').nth(i).check();
}

test('live settings save name and active selection atomically and survive reload', async ({ page }) => {
  const server = await setup(page); await settings(page);
  await expect(page.getByText('Outside the bank — Another artist')).toBeVisible();
  await expect(page.getByText(/Static preview/)).toHaveCount(0);
  const name = page.getByRole('textbox', { name: 'Name', exact: true });
  await name.fill('  Jeff updated  ');
  expect(server.writes).toHaveLength(0);
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Changes saved.' })).toBeVisible();
  expect(server.writes[0]).toEqual({ action: 'save_settings', name: 'Jeff updated' });
  await page.getByLabel('Active playlist').selectOption('23');
  await name.fill('Jeff again');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(name).toHaveValue('Jeff again');
  await expect(page.getByRole('button', { name: 'Save changes' })).toBeDisabled();
  expect(server.writes[1]).toEqual({ action: 'save_settings', name: 'Jeff again', active_playlist_id: 23 });
  await page.reload();
  await expect(name).toHaveValue('Jeff again');
  await expect(page.getByLabel('Active playlist')).toHaveValue('23');
});

test('live creation and confirmed deletion refresh the list and preserve no-active state', async ({ page }) => {
  const server = await setup(page); await builder(page); await selectThree(page);
  await page.getByRole('button', { name: 'Create playlist', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Playlist 26', exact: true })).toBeVisible();
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(0);
  expect(server.writes[0]).toEqual({ action: 'create', song_ids: [1, 2, 3] });
  await page.getByRole('button', { name: 'Delete Playlist 17', exact: true }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel', exact: true }).click();
  expect(server.writes).toHaveLength(1);
  await page.getByRole('button', { name: 'Delete Playlist 17', exact: true }).click();
  await expect(page.getByRole('dialog')).toContainText('No playlist will be active afterward.');
  await page.getByRole('dialog').getByRole('button', { name: 'Delete playlist', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Playlist 17', exact: true })).toHaveCount(0);
  expect(server.writes[1]).toEqual({ action: 'delete', playlist_id: 17 });
  await page.getByRole('button', { name: 'Back to Settings' }).click();
  await expect(page.getByLabel('Active playlist')).toHaveValue('');
  await expect(page.getByRole('option', { name: 'No active playlist selected.' })).toBeDisabled();
});

test('server quota conflict refreshes stale playlists without discarding selected songs', async ({ page }) => {
  const server = await setup(page); await builder(page); await selectThree(page);
  for (const id of [24, 25]) server.playlists.push({ ...server.playlists[1], playlistID: id });
  await page.getByRole('button', { name: 'Create playlist', exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('Maximum number of playlists reached');
  await expect(page.getByRole('heading', { name: 'Playlist 25', exact: true })).toBeVisible();
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(3);
  await expect(page.getByText(/of 4 playlists/)).toHaveCount(0);
});

test('stale active selection refreshes and keeps the name draft for review', async ({ page }) => {
  const server = await setup(page); await settings(page);
  await page.getByRole('textbox', { name: 'Name', exact: true }).fill('Keep my name draft');
  await page.getByLabel('Active playlist').selectOption('23');
  server.playlists[1].deleted_at = '2026-11-18';
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('alert')).toContainText('Playlist is unavailable');
  await expect(page.getByRole('textbox', { name: 'Name', exact: true })).toHaveValue('Keep my name draft');
  await expect(page.getByRole('option', { name: 'Playlist 23 is no longer available.' })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Save changes' })).toBeDisabled();
  await page.getByLabel('Active playlist').selectOption('17');
  await expect(page.getByRole('button', { name: 'Save changes' })).toBeEnabled();
});

test('ambiguous create results freeze retries until an explicit authoritative refresh', async ({ page }) => {
  const server = await setup(page); await builder(page); await selectThree(page);
  let release; const gate = new Promise(resolve => { release = resolve; });
  server.onMutation = async (route, body) => { server.apply(body); await gate; await route.abort('failed'); };
  const create = page.getByRole('button', { name: 'Create playlist', exact: true });
  await create.click();
  await expect(create).toBeDisabled();
  await expect(page.getByRole('checkbox').first()).toBeDisabled();
  await page.getByRole('link', { name: 'Settings', exact: true }).dispatchEvent('click');
  await expect(page.getByRole('heading', { name: 'Manage playlists', exact: true })).toBeVisible();
  release();
  await expect(page.getByRole('alert')).toContainText("We couldn't confirm the result.");
  expect(server.writes).toHaveLength(1);
  await expect(create).toBeDisabled();
  await page.getByRole('button', { name: 'Refresh playlists' }).click();
  await expect(page.getByRole('heading', { name: 'Playlist 26', exact: true })).toBeVisible();
  await expect(create).toBeEnabled();
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(3);
  expect(server.writes).toHaveLength(1);
  // Dismiss the ordinary unsaved-selection guard when Playwright closes the page.
  page.on('dialog', dialog => dialog.accept());
});

test('confirmed success stays successful if the follow-up read fails', async ({ page }) => {
  const server = await setup(page); await builder(page); await selectThree(page);
  server.onMutation = (route, body) => { const result = server.apply(body); server.failList = true; return route.fulfill(result); };
  await page.getByRole('button', { name: 'Create playlist', exact: true }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Playlist created.' })).toBeVisible();
  await expect(page.getByRole('alert')).toHaveText('Unable to load your data. Please try again.');
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(0);
  await page.getByRole('button', { name: 'Refresh playlists' }).click();
  await expect(page.getByRole('heading', { name: 'Playlist 26', exact: true })).toBeVisible();
  expect(server.writes).toHaveLength(1);
});

test('background refresh preserves a dirty name and does not silently revert another tab’s active choice', async ({ page }) => {
  const server = await setup(page); await settings(page);
  const name = page.getByRole('textbox', { name: 'Name', exact: true });
  await name.fill('My draft');
  const priorReads = server.listReads;
  server.playlists[0].is_active = false; server.playlists[1].is_active = true;
  await page.evaluate(() => window.dispatchEvent(new Event('focus')));
  await expect.poll(() => server.listReads).toBeGreaterThan(priorReads);
  await expect(page.getByText('Your saved settings changed. Review your draft before saving.')).toBeVisible();
  await expect(name).toHaveValue('My draft');
  await expect(name).toBeFocused();
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByLabel('Active playlist')).toHaveValue('23');
  expect(server.writes[0]).toEqual({ action: 'save_settings', name: 'My draft' });
});

test('late write response cannot redisplay data after sign-out', async ({ page }) => {
  const server = await setup(page); await settings(page);
  let release; const gate = new Promise(resolve => { release = resolve; });
  server.onMutation = async (route, body) => { const result = server.apply(body); await gate; await route.fulfill(result).catch(() => {}); };
  await page.getByRole('textbox', { name: 'Name', exact: true }).fill('Should stay hidden');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('button', { name: 'Save changes' })).toBeDisabled();
  await page.getByRole('button', { name: 'Log out' }).click();
  await expect(page.locator('#login-form')).toBeVisible();
  release();
  await expect(page.locator('#profile-name')).toHaveText('');
  await expect(page.locator('#playlist-views')).toBeHidden();
  await expect(page.locator('#app-navbar')).toBeHidden();
});

test('analytics errors do not block playlist navigation and failed reads are retriable', async ({ page }) => {
  const server = await setup(page);
  server.analyticsError = true;
  await page.reload();
  await expect(page.locator('#error')).toContainText('Analytics unavailable');
  server.failList = true;
  await page.getByRole('link', { name: 'Settings', exact: true }).click();
  await expect(page.getByText('You have no playlists yet.')).toHaveCount(0);
  await page.getByRole('button', { name: 'Retry playlists' }).click();
  await expect(page.getByRole('textbox', { name: 'Name', exact: true })).toHaveValue('Jeff');
});

test('unavailable song response reloads the bank and removes only unavailable selections', async ({ page }) => {
  const server = await setup(page); await builder(page); await selectThree(page);
  server.onMutation = route => {
    server.songs = server.songs.filter(song => song.songID !== 2);
    return route.fulfill({ status: 400, json: { code: 'INVALID_SONG_SELECTION', error: 'Unavailable songs' } });
  };
  await page.getByRole('button', { name: 'Create playlist', exact: true }).click();
  await expect(page.getByRole('alert')).toHaveText('Some selected songs are unavailable. Review your selection.');
  await expect(page.getByRole('checkbox')).toHaveCount(5);
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(2);
  await expect(page.getByRole('button', { name: 'Create playlist', exact: true })).toBeDisabled();
});

test('late playlist read cannot repopulate the signed-out page', async ({ page }) => {
  await setup(page); await settings(page);
  let release; const gate = new Promise(resolve => { release = resolve; });
  let started; const requested = new Promise(resolve => { started = resolve; });
  await page.route('**/rest/v1/Playlist?**', async route => {
    started(); await gate;
    await route.fulfill({ json: [{ playlistID: 999, userID: 8, is_active: true, deleted_at: null, PlaylistSong: [] }] }).catch(() => {});
  });
  await page.evaluate(() => window.dispatchEvent(new Event('focus')));
  await requested;
  await page.getByRole('button', { name: 'Log out' }).click();
  await expect(page.locator('#login-form')).toBeVisible();
  release();
  await expect(page.locator('#playlist-views')).toBeEmpty();
  await expect(page.locator('#app-navbar')).toBeHidden();
});

test('live song metadata renders safely at a narrow viewport', async ({ page }) => {
  const server = await setup(page);
  server.songs[0].name = '<img src=x onerror=alert(1)>';
  server.songs[0].artist = null; server.songs[0].album = null; server.songs[0].year = null;
  await page.setViewportSize({ width: 375, height: 812 });
  await builder(page);
  await expect(page.getByRole('checkbox').first()).toHaveAttribute('aria-label', '<img src=x onerror=alert(1)> — Unknown artist');
  await expect(page.locator('#playlist-views img')).toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
});
