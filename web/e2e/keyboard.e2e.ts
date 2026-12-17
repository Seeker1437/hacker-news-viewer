import { expect, test } from './feed';

test('the keyboard reaches the list choice, search, layout, stories and the pager in order', async ({
  page,
}) => {
  await page.goto('/');
  await expect(page.getByRole('listitem')).toHaveCount(20);

  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Newest' })).toBeFocused();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Top' })).toBeFocused();

  await page.keyboard.press('Tab');
  await expect(page.getByRole('searchbox', { name: 'Search stories' })).toBeFocused();

  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'List' })).toBeFocused();
  await page.keyboard.press('Tab');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('button', { name: 'Cards' })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('button', { name: 'Cards' })).toBeFocused();

  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Ask HN: question 45' })).toBeFocused();

  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: '0 comments', exact: true }).first()).toBeFocused();

  await page.getByRole('listitem').last().getByRole('link').last().focus();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Next' })).toBeFocused();
});

test('focus is visible on every kind of control', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('listitem')).toHaveCount(20);

  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Newest' })).toHaveCSS('outline-style', 'solid');
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'List' })).toHaveCSS('outline-style', 'solid');
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  const link = page.getByRole('link', { name: 'Ask HN: question 45' });
  await expect(link).toBeFocused();
  // The title covers its row, so the ring is drawn around the whole row.
  const ring = await link.evaluate((title) => {
    const card = title.closest('li')!.getBoundingClientRect();
    const after = getComputedStyle(title, '::after');
    return { style: after.outlineStyle, width: parseFloat(after.width), card: card.width };
  });
  expect(ring.style).toBe('solid');
  expect(ring.width).toBeCloseTo(ring.card, 0);

  await page.getByRole('listitem').last().getByRole('link').last().focus();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Next' })).toHaveCSS('outline-style', 'solid');
});

test('paging by keyboard keeps focus on the pager', async ({ page }) => {
  await page.goto('/');
  const next = page.getByRole('button', { name: 'Next' });
  await next.focus();

  await page.keyboard.press('Enter');

  await expect(page).toHaveURL(/\?page=2$/);
  await expect(page.getByText('Page 2 of 3')).toBeVisible();
  await expect(next).toBeFocused();
});
