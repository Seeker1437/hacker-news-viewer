import { Page } from '@playwright/test';
import { expect, test } from './feed';

test.use({ contextOptions: { reducedMotion: 'no-preference' } });

// A movement can be over before a test looks, so the page itself notes every story it styles.
async function watchStories(page: Page) {
  await page.addInitScript(() => {
    const moved = { count: 0 };
    Object.assign(window, { moved });
    new MutationObserver((records) => {
      moved.count += records.filter((r) => (r.target as Element).matches('li.card')).length;
    }).observe(document, { attributes: true, attributeFilter: ['style'], subtree: true });
  });
}

const moved = (page: Page) =>
  page.evaluate(() => (window as unknown as { moved: { count: number } }).moved.count);

const leftBehind = (page: Page) =>
  page
    .locator('li.card')
    .evaluateAll((stories) => stories.map((s) => s.getAttribute('style') ?? '').join(''));

test('stories rise in, then leave no trace of the movement', async ({ page }) => {
  await watchStories(page);
  await page.goto('/');
  await page.locator('li.card').first().waitFor();

  await expect.poll(() => moved(page)).toBeGreaterThan(0);
  await expect.poll(() => leftBehind(page)).toBe('');
  await expect(page.locator('li.card').first()).toHaveCSS('opacity', '1');
});

test('changing layout brings the stories in again and ends clean', async ({ page }) => {
  await watchStories(page);
  await page.goto('/');
  await page.locator('li.card').first().waitFor();
  await expect.poll(() => leftBehind(page)).toBe('');
  const before = await moved(page);

  await page.getByRole('button', { name: 'Cards' }).click();

  await expect.poll(() => moved(page)).toBeGreaterThan(before);
  await expect.poll(() => leftBehind(page)).toBe('');
});

test('nothing moves for a reader who asked for less motion', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await watchStories(page);
  await page.goto('/');
  await page.locator('li.card').first().waitFor();
  await page.getByRole('button', { name: 'Cards' }).click();
  await expect(page.locator('ol.cards')).toBeVisible();

  expect(await moved(page)).toBe(0);
});
