import { createClient } from '@supabase/supabase-js';
import { config } from './config.js';
import './styles.css';
import { createPlaylistViews } from './playlist-views.js';

const svgNamespace = 'http://www.w3.org/2000/svg';
const client = createClient(config.url, config.publishableKey);
const byId = (id) => document.getElementById(id);
const form = byId('login-form');
const panel = byId('profile-panel');
const profile = byId('profile');
const login = byId('login');
const logout = byId('logout');
const retry = byId('retry');
let registering = false;
let currentUser = null;
let generation = 0;
let pendingQuery = null;
const playlistViews = createPlaylistViews({ onNameSaved: name => { byId('profile-name').textContent = name; } });

function renderLineChart(containerID, points, valueKey, formatValue = (value) => value.toFixed(2)) {
  const container = byId(containerID);
  container.replaceChildren();

  if (points.length === 0) {
    container.textContent = 'No session data available yet.';
    return;
  }

  const width = 720;
  const height = 300;
  const margin = { top: 20, right: 25, bottom: 55, left: 65 };
  const chartWidth = width - margin.left - margin.right;
  const chartHeight = height - margin.top - margin.bottom;

  const values = points.map((point) => point[valueKey]);
  const dataMin = Math.min(...values);
  const dataMax = Math.max(...values);

  // Handle sessions where every value is the same.
  let minVal = dataMin;
  let maxVal = dataMax;

  if (minVal === maxVal) {
    minVal -= 1;
    maxVal += 1;
  }

  // Choose a clean interval for the Y-axis.
  const roughStep = (maxVal - minVal) / 4;
  const magnitude = Math.pow(10, Math.floor(Math.log10(roughStep)));
  const normalizedStep = roughStep / magnitude;

  let tickStep;

  if (normalizedStep <= 1) {
    tickStep = magnitude;
  } else if (normalizedStep <= 2) {
    tickStep = 2 * magnitude;
  } else if (normalizedStep <= 5) {
    tickStep = 5 * magnitude;
  } else {
    tickStep = 10 * magnitude;
  }

  minVal = Math.floor(minVal / tickStep) * tickStep;
  maxVal = Math.ceil(maxVal / tickStep) * tickStep;

  if (minVal === maxVal) {
    minVal -= tickStep;
    maxVal += tickStep;
  }

  const x = (index) => margin.left + (points.length === 1 ? chartWidth / 2 : index * chartWidth / (points.length - 1));
  const y = (value) => margin.top + chartHeight - ((value - minVal) / (maxVal - minVal)) * chartHeight;
  const svg = document.createElementNS(svgNamespace, 'svg');
  svg.setAttribute('viewBox', `0 0 ${width} ${height}`);
  svg.setAttribute('role', 'img');
  svg.setAttribute('aria-label', `${containerID} line graph`);
  svg.setAttribute('class', 'progress-chart');

  function addElement(tag, attributes, textContent) {
    const element = document.createElementNS(svgNamespace, tag);
    for (const [name, value] of Object.entries(attributes)) {
      element.setAttribute(name, value);
    }

    if (textContent !== undefined) {
      element.textContent = textContent;
    }

    svg.appendChild(element);
    return element;
  }

  //horizontal grid lines and y-axis labels
  const tickCount = Math.round((maxVal - minVal) / tickStep);

  for (let i = 0; i <= tickCount; i += 1) {
    const value = maxVal - i * tickStep;
    const position = y(value);

    addElement('line', {
      x1: margin.left,
      y1: position,
      x2: width - margin.right,
      y2: position,
      class: 'chart-gridline',
    });

    addElement('text', {
      x: margin.left - 10,
      y: position + 4,
      'text-anchor': 'end',
      class: 'chart-label',
    }, formatValue(value));
  }

  //x-axis labels of session dates
  points.forEach((point, index) => {
    addElement('text', {
      x: x(index),
      y: height - 20,
      'text-anchor': 'middle',
      class: 'chart-label',
    }, new Date(point.datetime).toLocaleDateString(undefined, {
      month: 'short',
      day: 'numeric',
    }));
  });

  //connect the session averages
  const linePoints = points.map((point, index) => `${x(index)},${y(point[valueKey])}`).join(' ');
  addElement('polyline', {
    points:linePoints,
    class: 'chart-line',
  });

  //draw a circle for each session
  points.forEach((point, index) => {
    addElement('circle', {
      cx: x(index),
      cy: y(point[valueKey]),
      r: 5,
      class: 'chart-point',
    });
  });

  container.appendChild(svg);
}

async function loadProgress(userID, controller, requestGeneration) {
  //get only current patient sessions
  const { data: sessions, error: sessionError } = await client
    .from('Session')
    .select('sessionID,datetime')
    .eq('userID', userID)
    .order('datetime', { ascending: true })
    .abortSignal(controller.signal);

  if (requestGeneration !== generation) return;
  if (sessionError) throw sessionError;
  if (!sessions || sessions.length === 0) {
    byId('session-count').textContent = '0';
    renderLineChart('accuracy-chart', [], 'accuracy');
    renderLineChart('strength-chart', [], 'strength');
    byId('dashboard').hidden = false;
    return;
  }

  const sessionIDs = sessions.map((session) => session.sessionID);

  //get short press accuracy
  const { data: shortPresses, error: shortPressError } = await client
    .from('ShortPress')
    .select('sessionID,accuracy')
    .eq('userID', userID)
    .in('sessionID', sessionIDs)
    .abortSignal(controller.signal);

  if (requestGeneration !== generation) return;
  if (shortPressError) throw shortPressError;

  //get long press force measurements
  const { data: longPresses, error: longPressError } = await client
    .from('LongPress')
    .select('sessionID,avgForce')
    .eq('userID', userID)
    .in('sessionID', sessionIDs)
    .abortSignal(controller.signal);

  if (requestGeneration !== generation) return;
  if (longPressError) throw longPressError;

  //calculate averages
  const accuracyPoints = sessions.map((session) => {
    const measurements = shortPresses.filter(
      (press) => press.sessionID === session.sessionID && press.accuracy !== null
    );

    const average = measurements.length
      ? measurements.reduce((sum, press) => sum + Number(press.accuracy), 0) / measurements.length
      : null;

    return {
      datetime: session.datetime,
      accuracy: average,
    };
  }).filter((point) => point.accuracy !== null);

  const strengthPoints = sessions.map((session) => {
    const measurements = longPresses.filter(
      (press) => press.sessionID === session.sessionID && press.avgForce !== null
    );

    const average = measurements.length
      ? measurements.reduce((sum, press) => sum + Number(press.avgForce), 0) / measurements.length
      : null;

    return {
      datetime: session.datetime,
      strength: average,
    };
  }).filter((point) => point.strength !== null);

  renderLineChart('accuracy-chart', accuracyPoints, 'accuracy', (value) => `${value.toFixed(1)}%`);
  renderLineChart('strength-chart', strengthPoints, 'strength');
  byId('session-count').textContent = sessions.length;
  byId('dashboard').hidden = false;
}

function showError(message = '') {
  byId('error').textContent = message;
  byId('error').hidden = !message;
}

function clearProfile() {
  profile.hidden = true;
  byId('dashboard').hidden = true;
  for (const id of ['profile-name', 'speed-level', 'strength-level']) byId(id).textContent = '';

}

function displaySession(session) {
  // Invalidate every in-flight query before switching accounts or signing out.
  generation += 1;
  pendingQuery?.abort();
  pendingQuery = null;
  currentUser = session?.user ?? null;
  clearProfile();
  playlistViews.stop();
  showError();
  retry.hidden = true;
  form.hidden = !!currentUser;
  panel.hidden = !currentUser;
  byId('status').textContent = currentUser ? 'Loading your profile…' : '';
  byId('password').value = '';
  byId('confirm-password').value = '';
  if (!currentUser) setMode(false);
  if (currentUser) {
    // Keep Supabase calls outside the synchronous auth callback to avoid locks.
    const expectedGeneration = generation;
    setTimeout(() => {
      if (expectedGeneration === generation) void loadProfile();
    }, 0);
  }
}

async function loadProfile() {
  const user = currentUser;
  if (!user) return;
  const requestGeneration = ++generation;
  pendingQuery?.abort();
  const controller = new AbortController();
  pendingQuery = controller;
  clearProfile();
  showError();
  retry.hidden = true;
  byId('status').textContent = 'Loading your profile…';
  try {
    if (!user.email) throw new Error('This account has no email address. Please contact your project administrator.');
    // User is the existing case-sensitive table. Never select passwords or other users.
    // Database RLS must independently enforce this email ownership (see supabase-access.sql).
    const { data, error } = await client.from('User')
      .select('userID,name,speed_level,strength_level')
      .eq('email', user.email)
      .abortSignal(controller.signal)
      .maybeSingle();
    if (requestGeneration !== generation) return;
    if (error) {
      console.error('Profile query error:', error);
      throw error;
    }
    if (!data) throw new Error('No profile is linked to this account. Please contact your project administrator.');
    byId('profile-name').textContent = data.name ?? 'Not set';
    byId('speed-level').textContent = data.speed_level ?? 'Not set';
    byId('strength-level').textContent = data.strength_level ?? 'Not set';
    profile.hidden = false;
    playlistViews.start(data);
    byId('status').textContent = 'Loading your progress...';
    await loadProgress(data.userID, controller, requestGeneration);
    if (requestGeneration !== generation) return;
    playlistViews.dashboardReady();
    byId('status').textContent = '';
  } catch (error) {
    if (requestGeneration !== generation) return;
    byId('status').textContent = '';
    showError(error.message);
    retry.hidden = false;
  } finally {
    if (requestGeneration === generation) pendingQuery = null;
  }
}

function setMode(value) {
  registering = value;
  showError();
  byId('status').textContent = '';
  byId('registration-name').hidden = !value;
  byId('registration-confirm').hidden = !value;
  byId('name').required = value;
  byId('confirm-password').required = value;
  byId('email-label').textContent = value ? 'Email' : 'Username';
  byId('password').autocomplete = value ? 'new-password' : 'current-password';
  byId('password').minLength = value ? 6 : 0;
  byId('password').value = '';
  byId('confirm-password').value = '';
  login.textContent = value ? 'Create account' : 'Sign in';
  byId('auth-mode').textContent = value ? 'Back to sign in' : 'Create an account';
}

byId('auth-mode').addEventListener('click', () => setMode(!registering));

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (login.disabled) return;
  showError();
  if (registering && !byId('name').value.trim()) {
    showError('Enter your name.');
    byId('name').focus();
    return;
  }
  if (registering && byId('password').value !== byId('confirm-password').value) {
    showError('Passwords do not match.');
    byId('confirm-password').focus();
    return;
  }
  const wasRegistering = registering;
  login.disabled = true;
  byId('auth-mode').disabled = true;
  byId('status').textContent = wasRegistering ? 'Creating account…' : 'Signing in…';
  try {
    const credentials = {
      email: byId('email').value.trim(),
      password: byId('password').value,
    };
    if (wasRegistering) {
      const { data, error } = await client.auth.signUp({
        ...credentials,
        options: { data: { name: byId('name').value.trim() } },
      });
      if (error) throw error;
      byId('name').value = '';
      if (!data.session && !currentUser) {
        setMode(false);
        byId('status').textContent = 'Check your email for a confirmation link, then sign in. If you already have an account, sign in with your existing password.';
      }
    } else {
      const { error } = await client.auth.signInWithPassword(credentials);
      if (error) throw error;
    }
  } catch {
    byId('status').textContent = '';
    showError(wasRegistering
      ? 'Unable to create an account. Check your details and password requirements, or try again later. If you already registered, confirm your email and sign in.'
      : 'Unable to sign in. Check your email and password, confirm your email if needed, and try again.');
    byId('password').focus();
  } finally {
    byId('password').value = '';
    byId('confirm-password').value = '';
    login.disabled = false;
    byId('auth-mode').disabled = false;
  }
});

logout.addEventListener('click', async () => {
  if (logout.disabled) return;
  logout.disabled = true;
  // Hide data immediately, including if sign-out subsequently fails.
  generation += 1;
  pendingQuery?.abort();
  clearProfile();
  playlistViews.stop();
  retry.hidden = true;
  showError();
  byId('status').textContent = 'Signing out…';
  try {
    const { error } = await client.auth.signOut({ scope: 'local' });
    if (error) throw error;
    displaySession(null);
    byId('email').focus();
  } catch {
    byId('status').textContent = '';
    if (!currentUser) {
      // Supabase can clear the local session even when server revocation fails.
      showError('Signed out on this browser. The server could not confirm logout.');
      byId('email').focus();
    } else {
      showError('Unable to log out. Please try again.');
      retry.hidden = false;
    }
  } finally {
    logout.disabled = false;
  }
});

retry.addEventListener('click', () => void loadProfile());

// Development-only fixture preview. It does not create an authenticated session.
const preview = import.meta.env.DEV && new URLSearchParams(location.search).has('preview');
if (preview) {
  form.hidden = true;
  panel.hidden = false;
  logout.hidden = true;
  byId('status').textContent = '';
  byId('profile-name').textContent = 'Jeff';
  byId('speed-level').textContent = '2';
  byId('strength-level').textContent = '3';
  byId('session-count').textContent = '0';
  renderLineChart('accuracy-chart', [], 'accuracy');
  renderLineChart('strength-chart', [], 'strength');
  playlistViews.start({ name: 'Jeff', speed_level: 2, strength_level: 3 }, new URLSearchParams(location.search).get('preview') || 'default');
  playlistViews.dashboardReady();
}

// INITIAL_SESSION restores saved sessions; SIGNED_OUT also covers other tabs.
if (!preview) client.auth.onAuthStateChange((event, session) => {
  if (event === 'INITIAL_SESSION' || event === 'SIGNED_IN' || event === 'SIGNED_OUT' || event === 'USER_UPDATED') {
    if (event === 'SIGNED_IN' && currentUser?.id === session?.user.id) return;
    displaySession(session);
  }
});
