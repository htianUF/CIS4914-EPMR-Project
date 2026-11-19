const compareSongs = (a, b) => (a.artist ?? '').localeCompare(b.artist ?? '', 'en', { sensitivity: 'base' })
  || a.name.localeCompare(b.name, 'en', { sensitivity: 'base' }) || a.songID - b.songID;
const element = (tag, text, className) => {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
};

export function createPlaylistViews({ onNameSaved }) {
  const root = document.getElementById('playlist-views');
  const navbar = document.getElementById('app-navbar');
  const dashboard = document.getElementById('dashboard');
  const profile = document.getElementById('profile');
  let state = null;
  let view = 'dashboard';
  let selected = new Set();
  let draftName = '';
  let draftActive = '';
  let baseline = { name: '', active: '' };
  let message = '';
  let error = '';
  let notice = '';
  let dialog = null;
  let listController = null;
  let songController = null;
  let mutationController = null;
  let listVersion = 0;
  let songVersion = 0;

  const visiblePlaylists = () => state.playlists.filter(p => !p.deleted_at);
  const activeID = () => String(visiblePlaylists().find(p => p.is_active)?.playlistID ?? '');
  const dirty = () => view === 'settings'
    ? draftName !== baseline.name || draftActive !== baseline.active
    : view === 'playlists' && selected.size > 0;
  const blocked = () => state.pending || state.refreshing || state.needsRefresh || !!state.listError;
  const invalidActive = () => !!draftActive && !visiblePlaylists().some(p => String(p.playlistID) === draftActive);

  function resetDrafts() {
    draftName = state.name; draftActive = activeID();
    baseline = { name: draftName, active: draftActive }; selected.clear(); notice = '';
  }
  function button(text, action, secondary = false) {
    const node = element('button', text, secondary ? 'secondary' : '');
    node.type = 'button'; node.addEventListener('click', action); return node;
  }
  function confirmAction(title, text, confirmLabel, action, trigger = document.activeElement) {
    if (dialog) return;
    dialog = element('dialog', undefined, 'confirmation');
    const heading = element('h2', title); heading.id = 'confirmation-title';
    dialog.setAttribute('aria-labelledby', heading.id);
    const actions = element('div', undefined, 'form-actions');
    const close = () => {
      dialog.close(); dialog.remove(); dialog = null;
      const replacement = [...root.querySelectorAll('button')].find(control => control.textContent === trigger?.textContent);
      (trigger?.isConnected ? trigger : replacement ?? root.querySelector('h2'))?.focus();
    };
    const cancel = button('Cancel', close, true);
    actions.append(cancel, button(confirmLabel, () => { close(); action(); }));
    dialog.append(heading, element('p', text), actions);
    dialog.addEventListener('cancel', event => { event.preventDefault(); close(); });
    document.body.append(dialog); dialog.showModal(); cancel.focus();
  }

  async function loadSettings({ unlock = false } = {}) {
    const current = state;
    const version = ++listVersion;
    listController?.abort();
    const controller = new AbortController(); listController = controller;
    current.refreshing = true; render();
    try {
      const data = await current.source.loadSettings(controller.signal);
      if (state !== current || version !== listVersion) return false;
      const keepDraft = view === 'settings' && dirty();
      const changed = current.name !== data.profile.name || activeID() !== String(data.playlists.find(p => p.is_active)?.playlistID ?? '');
      current.name = data.profile.name;
      current.speed = data.profile.speed_level; current.strength = data.profile.strength_level;
      current.playlists = data.playlists;
      current.listState = 'ready'; current.listError = '';
      if (unlock && current.needsRefresh) {
        current.needsRefresh = false; error = '';
        notice = 'Data refreshed. Review your playlists before submitting again.';
      }
      onNameSaved(current.name);
      if (!keepDraft) {
        draftName = current.name; draftActive = activeID();
        baseline = { name: draftName, active: draftActive };
      } else if (changed) notice = 'Your saved settings changed. Review your draft before saving.';
      return true;
    } catch (failure) {
      if (state !== current || version !== listVersion) return false;
      current.listError = failure.message;
      if (current.listState !== 'ready') current.listState = 'error';
      return false;
    } finally {
      if (state === current && version === listVersion) {
        current.refreshing = false; render();
      }
    }
  }

  async function loadSongs() {
    const current = state;
    const version = ++songVersion;
    songController?.abort();
    const controller = new AbortController(); songController = controller;
    current.songState = 'loading'; render();
    try {
      const songs = await current.source.loadSongs(controller.signal);
      if (state !== current || version !== songVersion) return;
      current.songs = songs;
      selected = new Set([...selected].filter(id => songs.some(song => song.songID === id)));
      current.songState = 'ready'; current.songError = '';
    } catch (failure) {
      if (state !== current || version !== songVersion) return;
      current.songState = 'error'; current.songError = failure.message;
    } finally {
      if (state === current && version === songVersion) render();
    }
  }

  function refresh() {
    if (!state || state.pending || state.refreshing) return;
    void loadSettings({ unlock: true });
  }
  function enterView() {
    render();
    if (view !== 'dashboard') {
      void loadSettings();
      if (view === 'playlists') void loadSongs();
    }
  }
  function navigate(target, fromHistory = false) {
    if (!state || target === view || state.pending) return;
    const go = () => {
      resetDrafts(); message = ''; if (!state.needsRefresh) error = ''; view = target;
      if (location.hash !== `#${target}`) {
        if (fromHistory) history.replaceState(null, '', `#${target}`);
        else history.pushState(null, '', `#${target}`);
      }
      enterView();
      (root.querySelector('h2') ?? document.getElementById('page-title')).focus();
    };
    if (dirty()) confirmAction('Discard unsaved changes?', 'Your unsaved changes will be lost.', 'Discard changes', go);
    else go();
  }
  function routeChanged() {
    if (!state) return;
    const target = ['settings', 'playlists'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'dashboard';
    if (target === view) return;
    if (dirty() || state.pending) history.replaceState(null, '', `#${view}`);
    navigate(target, true);
  }
  window.addEventListener('popstate', routeChanged);
  window.addEventListener('hashchange', routeChanged);
  navbar.addEventListener('click', event => {
    const link = event.target.closest('a');
    if (link && !event.metaKey && !event.ctrlKey && !event.shiftKey) {
      event.preventDefault(); navigate(link.hash.slice(1));
    }
  });
  window.addEventListener('beforeunload', event => {
    if (state && (dirty() || state.pending)) { event.preventDefault(); event.returnValue = ''; }
  });
  const refreshOnReturn = () => {
    if (state && !state.source.preview && !state.needsRefresh && view !== 'dashboard' && document.visibilityState === 'visible') refresh();
  };
  window.addEventListener('focus', refreshOnReturn);
  document.addEventListener('visibilitychange', refreshOnReturn);

  async function mutate(body) {
    if (blocked()) return;
    const current = state;
    listController?.abort(); ++listVersion;
    const controller = new AbortController(); mutationController = controller;
    current.pending = true; error = ''; message = ''; render();
    try {
      const result = await current.source.mutate(body, controller.signal);
      if (state !== current) return;
      if (body.action === 'create') {
        current.playlists.push({ playlistID: result.playlist_id, is_active: result.is_active, deleted_at: null,
          songs: current.songs.filter(song => body.song_ids.includes(song.songID)) });
        selected.clear(); message = 'Playlist created.';
      } else if (body.action === 'save_settings') {
        current.name = result.name;
        current.playlists.forEach(p => { p.is_active = p.playlistID === result.active_playlist_id; });
        onNameSaved(current.name); resetDrafts(); message = 'Changes saved.';
      } else {
        current.playlists = current.playlists.filter(p => p.playlistID !== body.playlist_id);
        message = 'Playlist deleted.';
      }
      // A refresh failure must not turn a confirmed commit into a failed write.
      await loadSettings();
    } catch (failure) {
      if (state !== current) return;
      error = failure.message;
      if (failure.ambiguous) current.needsRefresh = true;
      else if (['PLAYLIST_LIMIT_REACHED', 'PLAYLIST_NOT_FOUND', 'INVALID_SONG_SELECTION'].includes(failure.code)) {
        await loadSettings();
        if (failure.code === 'INVALID_SONG_SELECTION' && state === current) await loadSongs();
      }
    } finally {
      if (state === current) {
        current.pending = false; mutationController = null; render();
        if (body.action === 'delete') root.querySelector('h2')?.focus();
      }
    }
  }

  function playlistCards(canDelete) {
    const list = element('div', undefined, 'playlist-list');
    if (!visiblePlaylists().length) list.append(element('p', 'You have no playlists yet.'));
    for (const playlist of visiblePlaylists()) {
      const card = element('article', undefined, 'playlist-card');
      card.append(element('h3', `Playlist ${playlist.playlistID}`), element('p', `${playlist.songs.length} songs${playlist.is_active ? ' · Active' : ''}`));
      const songs = element('ul');
      for (const song of [...playlist.songs].sort(compareSongs)) songs.append(element('li', `${song.name} — ${song.artist ?? 'Unknown artist'}`));
      card.append(songs);
      if (canDelete) {
        const remove = button(`Delete Playlist ${playlist.playlistID}`, () => {
          confirmAction(`Delete Playlist ${playlist.playlistID}?`, `This playlist will be permanently removed from your playlist list. Your progress history will be preserved.${playlist.is_active ? ' No playlist will be active afterward.' : ''}`, 'Delete playlist', () => {
            void mutate({ action: 'delete', playlist_id: playlist.playlistID });
          });
        }, true);
        remove.disabled = blocked(); card.append(remove);
      }
      list.append(card);
    }
    return list;
  }

  function renderSettings() {
    const form = element('form', undefined, 'settings-form');
    const nameLabel = element('label', 'Name'); nameLabel.htmlFor = 'settings-name';
    const name = element('input'); name.id = 'settings-name'; name.maxLength = 200; name.required = true; name.autocomplete = 'name'; name.value = draftName;
    const validation = element('p', '', 'field-help'); validation.id = 'name-validation'; name.setAttribute('aria-describedby', validation.id);
    const activeLabel = element('label', 'Active playlist'); activeLabel.htmlFor = 'active-playlist';
    const select = element('select'); select.id = 'active-playlist';
    if (!draftActive || invalidActive()) {
      const option = element('option', invalidActive() ? `Playlist ${draftActive} is no longer available.` : 'No active playlist selected.');
      option.value = draftActive; option.disabled = true; select.append(option);
    }
    for (const p of visiblePlaylists()) { const option = element('option', `Playlist ${p.playlistID}`); option.value = p.playlistID; select.append(option); }
    select.value = draftActive; select.disabled = !visiblePlaylists().length;
    const activeError = element('p', invalidActive() ? 'Choose an available playlist or cancel your changes.' : '', 'field-help');
    const save = element('button', 'Save changes'); save.type = 'submit';
    const cancel = button('Cancel changes', () => { resetDrafts(); message = ''; error = ''; render(); document.getElementById('settings-name').focus(); }, true);
    function validate() {
      const valid = draftName.trim().length > 0 && draftName.trim().length <= 200;
      validation.textContent = valid ? '' : 'Enter a name between 1 and 200 characters.';
      name.setAttribute('aria-invalid', String(!valid));
      save.disabled = !dirty() || !valid || invalidActive() || blocked(); cancel.disabled = !dirty() || state.pending;
    }
    name.addEventListener('input', () => { draftName = name.value; validate(); });
    select.addEventListener('change', () => { draftActive = select.value; render(); });
    form.addEventListener('submit', event => {
      event.preventDefault(); if (save.disabled) return;
      const body = { action: 'save_settings', name: draftName.trim() };
      if (draftActive !== baseline.active && draftActive) body.active_playlist_id = Number(draftActive);
      void mutate(body);
    });
    const actions = element('div', undefined, 'form-actions'); actions.append(save, cancel);
    form.append(nameLabel, name, validation, element('p', `Speed level: ${state.speed ?? 'Not set'} · Strength level: ${state.strength ?? 'Not set'}`, 'field-help'), activeLabel, select, activeError, actions);
    root.append(form, element('h3', 'Your playlists'), playlistCards(false), button('Manage playlists', () => navigate('playlists'), true));
    validate();
  }

  function renderBuilder() {
    root.append(button('Back to Settings', () => navigate('settings'), true), element('h3', 'Saved playlists'), playlistCards(true), element('h3', 'Build a playlist'), element('p', 'Select 3 to 5 songs. Saved playlists cannot be edited.'));
    const bank = element('div', undefined, 'song-bank');
    const counter = element('p'); counter.setAttribute('aria-live', 'polite');
    const draft = element('ul'); draft.setAttribute('aria-label', 'Selected songs');
    const create = button('Create playlist', () => { void mutate({ action: 'create', song_ids: [...selected] }); });
    function updateSelection() {
      counter.textContent = `${selected.size} of 5 songs selected`;
      for (const input of bank.querySelectorAll('input')) input.disabled = state.pending || selected.size === 5 && !input.checked;
      draft.replaceChildren(...state.songs.filter(s => selected.has(s.songID)).sort(compareSongs).map(s => element('li', `${s.name} — ${s.artist ?? 'Unknown artist'}`)));
      create.disabled = selected.size < 3 || selected.size > 5 || state.songState !== 'ready' || blocked();
    }
    if (state.songState === 'loading' || state.songState === 'idle') bank.append(element('p', 'Loading songs…'));
    else if (state.songState === 'error') {
      const failure = element('p', state.songError, 'error'); failure.setAttribute('role', 'alert');
      bank.append(failure, button('Retry song bank', () => void loadSongs(), true));
    } else if (!state.songs.length) bank.append(element('p', 'No songs available.'));
    else for (const song of [...state.songs].sort(compareSongs)) {
      const label = element('label', undefined, 'song-option');
      const checkbox = element('input'); checkbox.type = 'checkbox'; checkbox.checked = selected.has(song.songID);
      checkbox.setAttribute('aria-label', `${song.name} — ${song.artist ?? 'Unknown artist'}`);
      checkbox.addEventListener('change', () => { if (checkbox.checked) selected.add(song.songID); else selected.delete(song.songID); updateSelection(); });
      const details = element('span'); details.append(element('strong', song.name), element('span', `${song.artist ?? 'Unknown artist'} · ${song.album ?? '—'} · ${song.year ?? '—'}`, 'song-metadata'));
      label.append(checkbox, details); bank.append(label);
    }
    root.append(bank, counter, draft, create); updateSelection();
  }

  function render() {
    dashboard.hidden = view !== 'dashboard' || !state.dashboardReady;
    profile.hidden = view !== 'dashboard';
    document.getElementById('welcome-heading').hidden = view !== 'dashboard';
    document.getElementById('logout').hidden = view !== 'dashboard';
    if (!state) return;
    const focus = document.activeElement;
    const focusedID = root.contains(focus) ? focus.id : '';
    const selection = focusedID && focus.tagName === 'INPUT' ? [focus.selectionStart, focus.selectionEnd] : null;
    root.replaceChildren(); root.hidden = view === 'dashboard';
    dashboard.hidden = view !== 'dashboard' || !state.dashboardReady;
    profile.hidden = view !== 'dashboard';
    for (const link of navbar.querySelectorAll('a')) {
      if (link.hash === `#${view}` || link.hash === '#settings' && view === 'playlists') link.setAttribute('aria-current', 'page');
      else link.removeAttribute('aria-current');
      if (state.pending) link.setAttribute('aria-disabled', 'true'); else link.removeAttribute('aria-disabled');
    }
    if (view === 'dashboard') return;
    const heading = element('h2', view === 'settings' ? 'Settings' : 'Manage playlists'); heading.tabIndex = -1;
    const status = element('p', state.pending ? 'Saving…' : message); status.setAttribute('role', 'status');
    const alert = element('p', error, 'error'); alert.setAttribute('role', 'alert'); alert.hidden = !error;
    root.append(heading);
    if (state.source.preview) root.append(element('p', 'Static preview — changes are temporary and reset on reload.', 'preview-notice'));
    root.append(status, alert);
    if (notice) root.append(element('p', notice, 'preview-notice'));
    if (state.listError) {
      const failure = element('p', state.listError, 'error'); failure.setAttribute('role', 'alert');
      root.append(failure);
    }
    if (state.needsRefresh || state.listError) root.append(button('Refresh playlists', refresh, true));
    if (state.refreshing) root.append(element('p', 'Refreshing playlists…'));
    if (state.listState !== 'ready') {
      if (state.listState === 'loading') root.append(element('p', 'Loading playlists…'));
      else root.append(button('Retry playlists', refresh, true));
    } else if (view === 'settings') renderSettings(); else renderBuilder();
    if (state.pending) for (const control of root.querySelectorAll('button,input,select')) control.disabled = true;
    if (focusedID) {
      const replacement = document.getElementById(focusedID);
      replacement?.focus();
      if (selection && replacement?.tagName === 'INPUT') replacement.setSelectionRange(...selection);
    }
  }

  return {
    start(data, source) {
      if (state) return;
      state = { source, name: data.name ?? '', speed: data.speed_level, strength: data.strength_level,
        playlists: [], songs: [], listState: 'loading', listError: '', songState: 'idle', songError: '',
        pending: false, refreshing: false, needsRefresh: false, dashboardReady: false };
      resetDrafts(); navbar.hidden = false;
      view = ['settings', 'playlists'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'dashboard';
      enterView();
    },
    dashboardReady() { if (state) { state.dashboardReady = true; render(); } },
    stop() {
      listController?.abort(); songController?.abort(); mutationController?.abort(); ++listVersion; ++songVersion;
      state = null; selected = new Set(); message = ''; error = ''; notice = '';
      root.replaceChildren(); root.hidden = true; navbar.hidden = true;
      if (dialog) { dialog.close(); dialog.remove(); dialog = null; }
    },
  };
}
