import { expect, test } from './feed';

test('search, paging, reload and Back all agree with the URL', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('status')).toHaveText('45 stories');
  await expect(page.getByRole('listitem')).toHaveCount(20);

  await page.getByRole('searchbox', { name: 'Search stories' }).fill('story number');
  await expect(page).toHaveURL(/\?q=story\+number$/);
  await expect(page.getByRole('status')).toHaveText('30 stories matching “story number”');

  await page.getByRole('button', { name: 'Next' }).click();
  await expect(page).toHaveURL(/\?q=story\+number&page=2$/);
  await expect(page.getByRole('listitem')).toHaveCount(10);

  await page.reload();
  await expect(page.getByRole('searchbox', { name: 'Search stories' })).toHaveValue('story number');
  await expect(page.getByText('Page 2 of 2')).toBeVisible();
  await expect(page.getByRole('listitem')).toHaveCount(10);

  await page.goBack();
  await expect(page).toHaveURL(/\?q=story\+number$/);
  await expect(page.getByText('Page 1 of 2')).toBeVisible();
  await expect(page.getByRole('listitem')).toHaveCount(20);
});

test('new stories are offered instead of shifting the list', async ({ page, feed }) => {
  await page.clock.install();
  await page.goto('/');
  const first = page.getByRole('listitem').first();
  await expect(first).toContainText('Ask HN: question 45');

  feed.arrive(3);
  await page.clock.fastForward(15_000);

  const show = page.getByRole('button', { name: 'Show 3 new stories' });
  await expect(show).toBeVisible();
  await expect(first).toContainText('Ask HN: question 45');

  await show.click();
  await expect(first).toContainText('Ask HN: question 48');
  await expect(show).toBeHidden();
});

test('a failed load can be retried', async ({ page, feed }) => {
  feed.failing = true;
  await page.goto('/');
  await expect(page.getByRole('alert')).toContainText('Couldn’t load stories');

  feed.failing = false;
  await page.getByRole('button', { name: 'Retry' }).click();

  await expect(page.getByRole('alert')).toBeHidden();
  await expect(page.getByRole('listitem')).toHaveCount(20);
});

test('pictures appear where an article offers one, without moving the text', async ({ page }) => {
  await page.goto('/');
  const rows = page.getByRole('listitem');
  await expect(rows).toHaveCount(20);

  // In the list, every row keeps its picture frame, its text and its details in the same columns,
  // with the picture first.
  const columns = await rows.evaluateAll((items) =>
    items.map((item) =>
      ['.thumbnail', '.heading', '.foot'].map((part) =>
        Math.round(item.querySelector(part)!.getBoundingClientRect().x),
      ),
    ),
  );
  expect(new Set(columns.map(String)).size).toBe(1);
  expect(columns[0][0]).toBeLessThan(columns[0][1]);
  expect(columns[0][1]).toBe(columns[0][2]);

  await page.getByRole('button', { name: 'Cards' }).click();
  await expect(page.locator('.thumbnail img')).toHaveCount(6);
  await expect(rows.nth(2).locator('img')).toHaveJSProperty('complete', true);

  // Cards 1 to 3 share the first row on this viewport: a discussion, a missing picture, a picture.
  const tops = await Promise.all(
    [0, 1, 2].map(async (row) => (await rows.nth(row).locator('.title').boundingBox())!.y),
  );
  expect(tops.map(Math.round)).toEqual([
    Math.round(tops[0]),
    Math.round(tops[0]),
    Math.round(tops[0]),
  ]);
  await expect(page.locator('.thumbnail')).toHaveCount(20);
  await expect(page.locator('.monogram')).toHaveCount(14);
});

test("the layout is a list first, and the reader's choice survives a reload", async ({ page }) => {
  await page.goto('/');
  const rows = page.getByRole('listitem');
  await expect(rows).toHaveCount(20);
  const width = () => rows.first().evaluate((row) => row.getBoundingClientRect().width);
  const listWidth = await width();
  expect(await rows.nth(1).evaluate((row) => row.getBoundingClientRect().x)).toBe(
    await rows.first().evaluate((row) => row.getBoundingClientRect().x),
  );

  await page.getByRole('button', { name: 'Cards' }).click();
  expect(await width()).toBeLessThan(listWidth / 2);
  await expect(page).toHaveURL('/');

  await page.reload();
  await expect(rows).toHaveCount(20);
  await expect(page.getByRole('button', { name: 'Cards' })).toHaveAttribute('aria-pressed', 'true');
  expect(await width()).toBeLessThan(listWidth / 2);
});

test('the event stream brings new counts and new stories without waiting for a timer', async ({
  page,
  feed,
}) => {
  let send!: (events: string) => void;
  feed.events = new Promise((resolve) => (send = resolve));
  await page.goto('/');
  const first = page.getByRole('listitem').first();
  await expect(first).toContainText('135');

  feed.arrive(2);
  send(
    'event: story\ndata: {"id":45,"score":999,"comments":7}\n\n' +
      'event: newest\ndata: {"newest":47}\n\n',
  );

  await expect(first.getByRole('link', { name: '7 comments' })).toBeVisible();
  await expect(first).toContainText('999');
  await expect(page.getByRole('button', { name: 'Show 2 new stories' })).toBeVisible();
  await expect(first).toContainText('Ask HN: question 45');
});

test('the front page is one click away, lives in the URL, and offers no new stories', async ({
  page,
  feed,
}) => {
  await page.goto('/');
  await expect(page.getByRole('button', { name: 'Newest' })).toHaveAttribute(
    'aria-pressed',
    'true',
  );

  await page.getByRole('button', { name: 'Top' }).click();

  await expect(page).toHaveURL(/[?]feed=top$/);
  await expect(page.getByRole('status')).toHaveText('30 stories');
  await expect(page.getByRole('button', { name: 'Top' })).toHaveAttribute('aria-pressed', 'true');

  // Stories that arrive later belong to the newest list. The front page says nothing about them.
  feed.arrive(3);
  await page.reload();
  await expect(page.getByRole('button', { name: 'Top' })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('button', { name: /new stor/ })).toHaveCount(0);

  await page.getByRole('searchbox').fill('ask');
  await expect(page).toHaveURL(/[?]feed=top&q=ask$/);

  await page.goBack();
  await expect(page.getByRole('button', { name: 'Newest' })).toHaveAttribute(
    'aria-pressed',
    'true',
  );
  await expect(page.getByRole('status')).toHaveText('48 stories');
});

test('a summary the server learns later appears without moving the row', async ({ page, feed }) => {
  let send!: (events: string) => void;
  feed.events = new Promise((resolve) => (send = resolve));
  await page.goto('/');
  const row = page.getByRole('listitem').filter({ hasText: 'Story number 44' });
  const top = (await row.boundingBox())!.y;
  await expect(row.locator('.summary')).toHaveCount(0);

  send('event: summary\ndata: {"id":44,"summary":"How the article describes <b>itself</b>."}\n\n');

  await expect(row.locator('.summary')).toHaveText('How the article describes <b>itself</b>.');
  expect((await row.boundingBox())!.y).toBe(top);
});
