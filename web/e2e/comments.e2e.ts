import AxeBuilder from '@axe-core/playwright';
import { expect, test } from './feed';

test("the list opens a story's comments under its row, nested, and closes them again", async ({
  page,
}) => {
  await page.goto('/');
  await page.getByRole('button', { name: 'List' }).click();
  const row = page.getByRole('listitem').filter({ hasText: 'Story number 44' }).first();
  const toggle = row.getByRole('link', { name: /comments?$/ });

  await toggle.click();

  const comments = row.getByRole('region', { name: /^Comments on/ });
  await expect(comments.getByText('Comment 1 on story 44.')).toBeVisible();
  await expect(comments.getByText('Comment 1000 on story 44.')).toBeVisible();
  await expect(comments.getByRole('link', { name: '3 more replies on Hacker News' })).toBeVisible();
  await expect(
    comments.getByRole('link', { name: 'All 12 comments on Hacker News' }),
  ).toHaveAttribute('href', 'https://news.ycombinator.com/item?id=44');
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await expect(page).toHaveURL(/localhost/);

  await comments.getByRole('button', { name: 'Show more comments' }).click();
  await expect(comments.getByText('Comment 7 on story 44.')).toBeVisible();
  await expect(comments.getByRole('button', { name: 'Show more comments' })).toHaveCount(0);

  const results = await new AxeBuilder({ page }).include('app-story-comments').analyze();
  expect(results.violations).toEqual([]);

  await toggle.click();
  await expect(comments).toHaveCount(0);
});

test('cards open the comments in a sheet that Escape closes', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: 'Cards' }).click();
  const card = page.getByRole('listitem').filter({ hasText: 'Story number 43' }).first();

  await card.getByRole('link', { name: /comments?$/ }).click();

  const sheet = page.getByRole('dialog', { name: /^Comments on/ });
  await expect(sheet.getByText('Comment 1 on story 43.')).toBeVisible();
  const results = await new AxeBuilder({ page }).include('dialog').analyze();
  expect(results.violations).toEqual([]);

  await page.keyboard.press('Escape');

  await expect(sheet).toHaveCount(0);
  await expect(card.getByRole('link', { name: /comments?$/ })).toHaveAttribute(
    'aria-expanded',
    'false',
  );
});
