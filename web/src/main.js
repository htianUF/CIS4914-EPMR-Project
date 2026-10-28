import { createClient } from '@supabase/supabase-js';
import { config } from './config.js';
import './styles.css';

const client = createClient(config.url, config.publishableKey);
const byId = (id) => document.getElementById(id);
const form = byId('login-form');
const panel = byId('profile-panel');
const profile = byId('profile');
const login = byId('login');
const logout = byId('logout');
const retry = byId('retry');
let currentUser = null;
let generation = 0;
let pendingQuery = null;

function showError(message = '') {
  byId('error').textContent = message;
  byId('error').hidden = !message;
}

function clearProfile() {
  profile.hidden = true;
  for (const id of ['profile-name', 'speed-level', 'strength-level']) byId(id).textContent = '';
}

function displaySession(session) {
  // Invalidate every in-flight query before switching accounts or signing out.
  generation += 1;
  pendingQuery?.abort();
  pendingQuery = null;
  currentUser = session?.user ?? null;
  clearProfile();
  showError();
  retry.hidden = true;
  form.hidden = !!currentUser;
  panel.hidden = !currentUser;
  byId('page-title').textContent = currentUser ? 'Your profile.' : 'Welcome back.';
  byId('intro').hidden = !!currentUser;
  byId('status').textContent = currentUser ? 'Loading your profile…' : '';
  byId('password').value = '';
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
      .select('name,speed_level,strength_level')
      .eq('email', user.email)
      .abortSignal(controller.signal)
      .maybeSingle();
    if (requestGeneration !== generation) return;
    if (error) throw new Error('Your profile could not be loaded. Try again or contact your project administrator.');
    if (!data) throw new Error('No profile is linked to this account. Please contact your project administrator.');
    byId('profile-name').textContent = data.name ?? 'Not set';
    byId('speed-level').textContent = data.speed_level ?? 'Not set';
    byId('strength-level').textContent = data.strength_level ?? 'Not set';
    profile.hidden = false;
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

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (login.disabled) return;
  login.disabled = true;
  showError();
  byId('status').textContent = 'Signing in…';
  try {
    const { error } = await client.auth.signInWithPassword({
      email: byId('email').value.trim(),
      password: byId('password').value,
    });
    if (error) throw error;
  } catch {
    byId('status').textContent = '';
    showError('Unable to sign in. Check your email and password, confirm your email if needed, and try again.');
    byId('password').value = '';
    byId('password').focus();
  } finally {
    login.disabled = false;
  }
});

logout.addEventListener('click', async () => {
  if (logout.disabled) return;
  logout.disabled = true;
  // Hide data immediately, including if sign-out subsequently fails.
  generation += 1;
  pendingQuery?.abort();
  clearProfile();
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

// INITIAL_SESSION restores saved sessions; SIGNED_OUT also covers other tabs.
client.auth.onAuthStateChange((event, session) => {
  if (event === 'INITIAL_SESSION' || event === 'SIGNED_IN' || event === 'SIGNED_OUT' || event === 'USER_UPDATED') {
    if (event === 'SIGNED_IN' && currentUser?.id === session?.user.id) return;
    displaySession(session);
  }
});
