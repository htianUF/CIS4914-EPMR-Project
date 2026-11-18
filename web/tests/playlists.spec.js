import { test, expect } from '@playwright/test';

test('settings drafts save locally, cancel, and require discard on navigation', async ({ page }) => {
  await page.goto('/?preview#settings');
  const name = page.getByRole('textbox', { name: 'Name', exact: true });
  const save = page.getByRole('button', { name: 'Save changes' });
  await expect(save).toBeDisabled();
  await name.fill('   ');
  await expect(save).toBeDisabled();
  await name.fill('Jeff updated');
  await page.getByRole('link', { name: 'EPMR Therapy' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel', exact: true }).click();
  await expect(name).toHaveValue('Jeff updated');
  await save.click();
  await expect(page.getByRole('status').filter({ hasText: 'Changes saved.' })).toBeVisible();
  await name.fill('Discard me');
  await page.getByRole('button', { name: 'Cancel changes' }).click();
  await expect(name).toHaveValue('Jeff updated');
  await page.getByRole('link', { name: 'EPMR Therapy' }).click();
  await expect(page.locator('#profile-name')).toHaveText('Jeff updated');
  await page.goBack();
  await expect(name).toBeVisible();
});

test('builder enforces 3–5 songs and reports the four-playlist limit', async ({ page }) => {
  await page.goto('/?preview=limit#playlists');
  const boxes = page.getByRole('checkbox');
  const create = page.getByRole('button', { name: 'Create playlist', exact: true });
  await boxes.nth(0).check(); await boxes.nth(1).check();
  await expect(create).toBeDisabled();
  await boxes.nth(2).check(); await boxes.nth(3).check(); await boxes.nth(4).check();
  await expect(boxes.nth(5)).toBeDisabled();
  await boxes.nth(4).uncheck();
  await expect(boxes.nth(5)).toBeEnabled();
  await create.click();
  await expect(page.getByRole('alert')).toHaveText('Maximum number of playlists reached');
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(4);
});

test('first creation activates; deleting active playlist requires confirmation', async ({ page }) => {
  await page.goto('/?preview=empty#playlists');
  for (const index of [0, 1, 2]) await page.getByRole('checkbox').nth(index).check();
  await page.getByRole('button', { name: 'Create playlist', exact: true }).click();
  await expect(page.getByText('3 songs · Active')).toBeVisible();
  await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(0);
  await page.getByRole('button', { name: 'Delete Playlist 26' }).click();
  await expect(page.getByRole('dialog')).toContainText('No playlist will be active afterward.');
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Delete Playlist 26' })).toBeFocused();
  await page.getByRole('button', { name: 'Delete Playlist 26' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Delete playlist', exact: true }).click();
  await expect(page.getByText('You have no playlists yet.')).toBeVisible();
  await page.getByRole('button', { name: 'Back to Settings' }).click();
  await expect(page.getByLabel('Active playlist')).toBeDisabled();
});

test('fixture states, independent saved contents, and mobile layout', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 812 });
  await page.goto('/?preview=empty-bank#playlists');
  await expect(page.getByText('No songs available.')).toBeVisible();
  await expect(page.getByText('Beyond the bank — Sample artist')).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
  await page.goto('/?preview=error#playlists');
  await page.getByRole('button', { name: 'Retry song bank' }).click();
  await expect(page.getByRole('checkbox')).toHaveCount(10);
  await page.goto('/?preview=no-active#settings');
  await expect(page.getByLabel('Active playlist')).toHaveValue('');
  await expect(page.getByRole('option', { name: 'No active playlist selected.' })).toBeDisabled();
});


test('failed list reads retry and failed saves preserve the draft', async ({ page }) => {
  await page.goto('/?preview=playlist-error#settings');
  await expect(page.getByText('You have no playlists yet.')).toHaveCount(0);
  await page.getByRole('button', { name: 'Retry playlists' }).click();
  await expect(page.getByRole('textbox', { name: 'Name', exact: true })).toBeVisible();
  await page.goto('/?preview=save-error#settings');
  await page.getByRole('textbox', { name: 'Name', exact: true }).fill('Keep this draft');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByRole('alert')).toHaveText('Unable to save changes. Please try again.');
  await expect(page.getByRole('textbox', { name: 'Name', exact: true })).toHaveValue('Keep this draft');
});
