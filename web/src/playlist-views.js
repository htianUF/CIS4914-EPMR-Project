import { createPlaylistFixtures } from './playlist-fixtures.js';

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
  let message = '';
  let error = '';
  let dialog = null;

  const visiblePlaylists = () => state.playlists.filter(p => !p.deleted_at);
  const activeID = () => String(visiblePlaylists().find(p => p.is_active)?.playlistID ?? '');
  const dirty = () => view === 'settings'
    ? draftName !== state.name || draftActive !== activeID()
    : view === 'playlists' && selected.size > 0;
  function resetDrafts() { draftName = state.name; draftActive = activeID(); selected.clear(); }
  function button(text, action, secondary = false) {
    const node = element('button', text, secondary ? 'secondary' : '');
    node.type = 'button';
    node.addEventListener('click', action);
    return node;
  }
  function confirmAction(title, text, confirmLabel, action, trigger = document.activeElement) {
    dialog = element('dialog', undefined, 'confirmation');
    const heading = element('h2', title);
    heading.id = 'confirmation-title';
    dialog.setAttribute('aria-labelledby', heading.id);
    const actions = element('div', undefined, 'form-actions');
    const close = () => { dialog.close(); dialog.remove(); dialog = null; trigger?.focus(); };
    const cancel = button('Cancel', close, true);
    actions.append(cancel, button(confirmLabel, () => { close(); action(); }));
    dialog.append(heading, element('p', text), actions);
    dialog.addEventListener('cancel', event => { event.preventDefault(); close(); });
    document.body.append(dialog);
    dialog.showModal();
    cancel.focus();
  }
  function navigate(target) {
    if (target === view) return;
    const go = () => {
      resetDrafts(); message = ''; error = ''; view = target;
      if (location.hash !== `#${target}`) history.pushState(null, '', `#${target}`);
      render();
      (root.querySelector('h2') ?? document.getElementById('page-title')).focus();
    };
    if (dirty()) confirmAction('Discard unsaved changes?', 'Your unsaved changes will be lost.', 'Discard changes', go);
    else go();
  }
  function routeChanged() {
    if (!state) return;
    const target = ['settings', 'playlists'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'dashboard';
    // Keep the URL on the current view until the user confirms a dirty transition.
    history.replaceState(null, '', `#${view}`);
    navigate(target);
  }
  window.addEventListener('popstate', routeChanged);
  navbar.addEventListener('click', event => {
    const link = event.target.closest('a');
    if (link && !event.metaKey && !event.ctrlKey && !event.shiftKey) {
      event.preventDefault(); navigate(link.hash.slice(1));
    }
  });
  window.addEventListener('beforeunload', event => {
    if (state && dirty()) { event.preventDefault(); event.returnValue = ''; }
  });
  function playlistCards(canDelete) {
    const list = element('div', undefined, 'playlist-list');
    if (!visiblePlaylists().length) list.append(element('p', 'You have no playlists yet.'));
    for (const playlist of visiblePlaylists()) {
      const card = element('article', undefined, 'playlist-card');
      card.append(element('h3', `Playlist ${playlist.playlistID}`), element('p', `${playlist.songs.length} songs${playlist.is_active ? ' · Active' : ''}`));
      const songs = element('ul');
      for (const song of [...playlist.songs].sort(compareSongs)) songs.append(element('li', `${song.name} — ${song.artist ?? 'Unknown artist'}`));
      card.append(songs);
      if (canDelete) card.append(button(`Delete Playlist ${playlist.playlistID}`, () => {
        confirmAction(`Delete Playlist ${playlist.playlistID}?`, `This playlist will be permanently removed from your playlist list. Your progress history will be preserved.${playlist.is_active ? ' No playlist will be active afterward.' : ''}`, 'Delete playlist', () => {
          if (state.scenario === 'delete-error') { error = 'Unable to delete playlist. Please try again.'; message = ''; render(); return; }
          playlist.deleted_at = new Date().toISOString(); playlist.is_active = false;
          message = 'Playlist deleted.'; error = ''; render(); root.querySelector('h2').focus();
        });
      }, true));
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
    if (!activeID()) { const option = element('option', 'No active playlist selected.'); option.value = ''; option.disabled = true; select.append(option); }
    for (const p of visiblePlaylists()) { const option = element('option', `Playlist ${p.playlistID}`); option.value = p.playlistID; select.append(option); }
    select.value = draftActive; select.disabled = !visiblePlaylists().length;
    const save = element('button', 'Save changes'); save.type = 'submit';
    const cancel = button('Cancel changes', () => { resetDrafts(); message = ''; error = ''; render(); document.getElementById('settings-name').focus(); }, true);
    function validate() {
      const valid = draftName.trim().length > 0 && draftName.trim().length <= 200;
      validation.textContent = valid ? '' : 'Enter a name between 1 and 200 characters.';
      name.setAttribute('aria-invalid', String(!valid)); save.disabled = !dirty() || !valid; cancel.disabled = !dirty();
    }
    name.addEventListener('input', () => { draftName = name.value; validate(); });
    select.addEventListener('change', () => { draftActive = select.value; validate(); });
    form.addEventListener('submit', event => {
      event.preventDefault(); if (save.disabled) return;
      if (state.scenario === 'save-error') { error = 'Unable to save changes. Please try again.'; message = ''; render(); return; }
      state.name = draftName.trim();
      if (draftActive) for (const p of visiblePlaylists()) p.is_active = String(p.playlistID) === draftActive;
      onNameSaved(state.name); resetDrafts(); message = 'Changes saved.'; error = ''; render();
    });
    const actions = element('div', undefined, 'form-actions'); actions.append(save, cancel);
    form.append(nameLabel, name, validation, element('p', `Speed level: ${state.speed ?? 'Not set'} · Strength level: ${state.strength ?? 'Not set'}`, 'field-help'), activeLabel, select, actions);
    root.append(form, element('h3', 'Your playlists'), playlistCards(false), button('Manage playlists', () => navigate('playlists'), true));
    validate();
  }
  function renderBuilder() {
    root.append(button('Back to Settings', () => navigate('settings'), true), element('h3', 'Saved playlists'), playlistCards(true), element('h3', 'Build a playlist'), element('p', 'Select 3 to 5 songs. Saved playlists cannot be edited.'));
    const bank = element('div', undefined, 'song-bank');
    const counter = element('p'); counter.setAttribute('aria-live', 'polite');
    const draft = element('ul'); draft.setAttribute('aria-label', 'Selected songs');
    const create = button('Create playlist', () => {
      if (state.scenario === 'create-error') { error = 'Unable to create playlist. Please try again.'; message = ''; render(); return; }
      if (visiblePlaylists().length >= 4) { error = 'Maximum number of playlists reached'; message = ''; render(); return; }
      state.playlists.push({ playlistID: state.nextID++, is_active: visiblePlaylists().length === 0, deleted_at: null, songs: state.songs.filter(song => selected.has(song.songID)) });
      selected.clear(); message = 'Playlist created.'; error = ''; render();
    });
    function updateSelection() {
      counter.textContent = `${selected.size} of 5 songs selected`;
      for (const input of bank.querySelectorAll('input')) input.disabled = selected.size === 5 && !input.checked;
      draft.replaceChildren(...state.songs.filter(s => selected.has(s.songID)).sort(compareSongs).map(s => element('li', `${s.name} — ${s.artist ?? 'Unknown artist'}`)));
      create.disabled = selected.size < 3 || selected.size > 5 || state.loadState !== 'ready';
    }
    if (state.loadState === 'loading') bank.append(element('p', 'Loading songs…'));
    else if (state.loadState === 'error') {
      const failure = element('p', 'Unable to load songs. Please try again.', 'error');
      failure.setAttribute('role', 'alert');
      bank.append(failure, button('Retry song bank', () => { state.loadState = 'ready'; render(); }, true));
    }
    else if (!state.songs.length) bank.append(element('p', 'No songs available.'));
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
    if (!state) return;
    root.replaceChildren(); root.hidden = view === 'dashboard';
    dashboard.hidden = view !== 'dashboard' || !state.dashboardReady;
    profile.hidden = view !== 'dashboard';
    for (const link of navbar.querySelectorAll('a')) {
      if (link.hash === `#${view}` || link.hash === '#settings' && view === 'playlists') link.setAttribute('aria-current', 'page');
      else link.removeAttribute('aria-current');
    }
    if (view === 'dashboard') return;
    const heading = element('h2', view === 'settings' ? 'Settings' : 'Manage playlists'); heading.tabIndex = -1;
    const status = element('p', message); status.setAttribute('role', 'status');
    const alert = element('p', error, error ? 'error' : ''); alert.setAttribute('role', 'alert');
    root.append(heading, element('p', 'Static preview — changes are temporary and reset on reload.', 'preview-notice'), status, alert);
    if (state.listState !== 'ready') {
      if (state.listState === 'loading') root.append(element('p', 'Loading playlists…'));
      else {
        const failure = element('p', 'Unable to load playlists. Please try again.', 'error');
        failure.setAttribute('role', 'alert');
        root.append(failure, button('Retry playlists', () => { state.listState = 'ready'; render(); }, true));
      }
      return;
    }
    if (view === 'settings') renderSettings(); else renderBuilder();
  }
  return {
    start(data, scenario = 'default') {
      if (state) return;
      state = { ...createPlaylistFixtures(scenario), name: data.name ?? '', speed: data.speed_level, strength: data.strength_level, nextID: 26, scenario, listState: scenario === 'playlist-error' ? 'error' : scenario === 'playlist-loading' ? 'loading' : 'ready', loadState: ['loading', 'error'].includes(scenario) ? scenario : 'ready', dashboardReady: false };
      resetDrafts(); navbar.hidden = false;
      view = ['settings', 'playlists'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'dashboard'; render();
    },
    dashboardReady() { if (state) { state.dashboardReady = true; render(); } },
    stop() { state = null; selected = new Set(); root.replaceChildren(); root.hidden = true; navbar.hidden = true; if (dialog) { dialog.close(); dialog.remove(); dialog = null; } },
  };
}
