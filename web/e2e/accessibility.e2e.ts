import AxeBuilder from '@axe-core/playwright';
import { expect, test } from './feed';

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`${colorScheme} theme`, () => {
    test.use({ colorScheme });

    for (const layout of ['List', 'Cards']) {
      test(`the stories as ${layout.toLowerCase()} have no axe violations`, async ({ page }) => {
        await page.goto('/');
        await page.getByRole('button', { name: layout }).click();
        await expect(page.getByRole('button', { name: layout })).toHaveAttribute(
          'aria-pressed',
          'true',
        );
        await expect(page.getByRole('listitem')).toHaveCount(20);

        expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
      });
    }

    test('the new-stories bar has no axe violations', async ({ page, feed }) => {
      await page.clock.install();
      await page.goto('/');
      await expect(page.getByRole('listitem')).toHaveCount(20);
      feed.arrive(2);
      await page.clock.fastForward(15_000);
      await expect(page.getByRole('button', { name: 'Show 2 new stories' })).toBeVisible();

      expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    });

    test('a search with no matches has no axe violations', async ({ page }) => {
      await page.goto('/?q=nothing-matches-this');
      await expect(page.getByRole('status')).toContainText('No stories match');

      expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    });

    test('the error state has no axe violations', async ({ page, feed }) => {
      feed.failing = true;
      await page.goto('/');
      await expect(page.getByRole('alert')).toBeVisible();

      expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
    });
  });
}
