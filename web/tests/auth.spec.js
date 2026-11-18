import { test, expect } from '@playwright/test';

const user = { id: 'e8e4af78-5dfe-43ed-9eae-fbbec9c1f4c3', email: 'player@example.com', aud: 'authenticated', role: 'authenticated' };
const encode = (value) => Buffer.from(JSON.stringify(value)).toString('base64url');
const session = {
  access_token: `${encode({ alg: 'HS256', typ: 'JWT' })}.${encode({ sub: user.id, email: user.email, exp: 4102444800 })}.test-signature`,
  refresh_token: 'mock-refresh-token',
  token_type: 'bearer', expires_in: 3600, expires_at: 4102444800, user,
};
const row = { userID: 1, name: 'Test Player', speed_level: 0, strength_level: 7 };

async function mockSupabase(page, { loginError = false, profileError = false, missing = false, logoutError = false, profileHandler } = {}) {
  await page.route(/\/(auth|rest)\/v1\//, async (route) => {
    const url = new URL(route.request().url());
    if (url.pathname === '/auth/v1/token') {
      expect(route.request().postDataJSON()).toMatchObject({ email: user.email, password: 'test-password' });
      return route.fulfill({ status: loginError ? 400 : 200, json: loginError ? { error_code: 'invalid_credentials', msg: 'Invalid login credentials' } : session });
    }
    if (url.pathname === '/auth/v1/logout') {
      expect(url.searchParams.get('scope')).toBe('local');
      return route.fulfill({ status: logoutError ? 500 : 204, ...(logoutError ? { json: { message: 'Unavailable' } } : {}) });
    }
    if (url.pathname === '/rest/v1/User') {
      expect(url.searchParams.get('select')).toBe('userID,name,speed_level,strength_level');
      expect(url.searchParams.get('authUserID')).toBe(`eq.${user.id}`);
      expect(url.searchParams.has('email')).toBe(false);
      expect(route.request().headers().authorization).toBe(`Bearer ${session.access_token}`);
      if (profileHandler) return profileHandler(route);
      return route.fulfill({ status: profileError ? 403 : 200, json: profileError ? { message: 'Permission denied' } : missing ? [] : [row] });
    }
    if (url.pathname === '/rest/v1/Session') return route.fulfill({ json: [] });
    throw new Error(`Unexpected Supabase request: ${url.pathname}`);
  });
}

async function signIn(page) {
  await page.goto('/');
  await page.getByLabel('Username', { exact: true }).fill(user.email);
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await expect(page.getByLabel('Username', { exact: true })).toHaveValue(user.email);
  await expect(page.getByLabel('Password', { exact: true })).toHaveValue('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
}

test('signs in, queries only the current profile, restores the session, and logs out', async ({ page }) => {
  await mockSupabase(page);
  await signIn(page);
  await expect(page.locator('#profile-name')).toHaveText(row.name);
  await expect(page.locator('#speed-level')).toHaveText('0');
  await expect(page.locator('#strength-level')).toHaveText('7');
  await expect(page.locator('#login-form')).toBeHidden();
  await page.reload();
  await expect(page.locator('#profile-name')).toHaveText(row.name);
  await page.getByRole('button', { name: 'Log out' }).click();
  await expect(page.locator('#login-form')).toBeVisible();
  await expect(page.locator('#profile-name')).toHaveText('');
  await page.reload();
  await expect(page.locator('#login-form')).toBeVisible();
});

test('invalid credentials keep the login form usable and clear the password', async ({ page }) => {
  await mockSupabase(page, { loginError: true });
  await signIn(page);
  await expect(page.getByRole('alert')).toContainText('Unable to sign in');
  await expect(page.getByLabel('Password', { exact: true })).toHaveValue('');
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeEnabled();
  await expect(page.locator('#profile-panel')).toBeHidden();
});

for (const scenario of ['missing', 'profileError']) {
  test(`${scenario} leaves logout and retry available without invented data`, async ({ page }) => {
    await mockSupabase(page, { [scenario]: true });
    await signIn(page);
    await expect(page.getByRole('alert')).toBeVisible();
    await expect(page.locator('#profile')).toBeHidden();
    await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible();
    await page.getByRole('button', { name: 'Log out' }).click();
    await expect(page.locator('#login-form')).toBeVisible();
  });
}

test('a late profile response cannot redisplay data after logout', async ({ page }) => {
  let release;
  const gate = new Promise((resolve) => { release = resolve; });
  let queryStarted;
  const started = new Promise((resolve) => { queryStarted = resolve; });
  await mockSupabase(page, { profileHandler: async (route) => {
    queryStarted();
    await gate;
    await route.fulfill({ json: [row] }).catch(() => {});
  } });
  await signIn(page);
  await started;
  await page.getByRole('button', { name: 'Log out' }).click();
  await expect(page.locator('#login-form')).toBeVisible();
  release();
  await expect(page.locator('#profile-name')).toHaveText('');
  await expect(page.locator('#profile-panel')).toBeHidden();
});

test('server logout failure still clears the local session and profile', async ({ page }) => {
  await mockSupabase(page, { logoutError: true });
  await signIn(page);
  await expect(page.locator('#profile-name')).toHaveText(row.name);
  await page.getByRole('button', { name: 'Log out' }).click();
  await expect(page.getByRole('alert')).toContainText('Signed out on this browser');
  await expect(page.locator('#profile-name')).toHaveText('');
  await expect(page.locator('#login-form')).toBeVisible();
  await page.reload();
  await expect(page.locator('#login-form')).toBeVisible();
});

test('profile strings render as text and the mobile page fits the viewport', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 812 });
  await mockSupabase(page, { profileHandler: (route) => route.fulfill({ json: [{ ...row, name: '<img src=x onerror=alert(1)>', strength_level: null }] }) });
  await signIn(page);
  await expect(page.locator('#profile-name')).toHaveText('<img src=x onerror=alert(1)>');
  await expect(page.locator('#profile-name img')).toHaveCount(0);
  await expect(page.locator('#strength-level')).toHaveText('Not set');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

for (const outcome of ['confirmation', 'failure', 'session']) {
  test(`registration handles ${outcome}`, async ({ page }) => {
    await mockSupabase(page);
    await page.route('**/auth/v1/signup', async route => {
      expect(route.request().postDataJSON()).toMatchObject({
        email: user.email, password: 'test-password', data: { name: 'New Player' },
      });
      return route.fulfill({ status: outcome === 'failure' ? 429 : 200,
        json: outcome === 'failure' ? { msg: 'Rate limit exceeded' }
          : outcome === 'session' ? session : { ...user, identities: [] } });
    });
    await page.goto('/');
    await page.getByRole('button', { name: 'Create an account', exact: true }).click();
    await page.getByLabel('Name', { exact: true }).fill('New Player');
    await page.getByLabel('Email', { exact: true }).fill(user.email);
    await page.getByLabel('Password', { exact: true }).fill('test-password');
    await page.getByLabel('Confirm password', { exact: true }).fill('different-password');
    await page.getByRole('button', { name: 'Create account', exact: true }).click();
    await expect(page.getByRole('alert')).toHaveText('Passwords do not match.');
    await page.getByLabel('Confirm password', { exact: true }).fill('test-password');
    await page.getByRole('button', { name: 'Create account', exact: true }).click();
    if (outcome === 'failure') {
      await expect(page.getByRole('alert')).toContainText('Unable to create an account');
      await expect(page.getByRole('button', { name: 'Create account', exact: true })).toBeEnabled();
      await expect(page.getByLabel('Password', { exact: true })).toHaveValue('');
    } else if (outcome === 'session') {
      await expect(page.locator('#profile-name')).toHaveText(row.name);
    } else {
      await expect(page.getByRole('status')).toContainText('Check your email');
      await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible();
      await expect(page.locator('#profile-panel')).toBeHidden();
    }
  });
}
