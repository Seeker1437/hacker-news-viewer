import { test as base } from '@playwright/test';
import type { Story, StoryPage } from '../src/app/stories/data/story';

/** A stand-in for the API that a test can change while the page is open. */
export class Feed {
  /** What the event stream sends, or null for no stream. A test may hold it open with a promise. */
  events: string | null | Promise<string> = null;

  failing = false;
  private stories: Story[] = [];

  constructor(count: number) {
    this.arrive(count);
  }

  /** Adds stories that are newer than everything already in the feed. */
  arrive(count: number) {
    for (let added = 0; added < count; added++) {
      const id = this.stories.length + 1;
      this.stories.unshift({
        id,
        title: id % 3 === 0 ? `Ask HN: question ${id}` : `Story number ${id}`,
        url: id % 3 === 0 ? null : `https://example.com/story/${id}`,
        by: `author${id}`,
        time: new Date(Date.UTC(2026, 0, 1, 0, id)).toISOString(),
        score: id * 3,
        comments: id % 5,
        summary:
          id % 3 === 0
            ? `What is the best way to handle question ${id}? I have tried the obvious things and would like to hear how other people approach it in practice.`
            : null,
      });
    }
  }

  clear() {
    this.stories = [];
  }

  page(query: URLSearchParams): StoryPage {
    const term = (query.get('search') ?? '').toLowerCase();
    const page = Number(query.get('page') ?? 1);
    const pageSize = Number(query.get('pageSize') ?? 20);
    const asked = query.get('anchor');
    if (query.get('feed') === 'top') {
      // The front page is ranked, not dated: highest score first here, with no anchor.
      const ranked = this.stories
        .filter((story) => story.title.toLowerCase().includes(term))
        .sort((a, b) => b.score - a.score || a.id - b.id)
        .slice(0, 30);
      return {
        items: ranked.slice((page - 1) * pageSize, page * pageSize),
        page,
        pageSize,
        totalCount: ranked.length,
        totalPages: Math.ceil(ranked.length / pageSize),
        anchor: null,
        newerCount: 0,
      };
    }
    const matching = this.stories.filter((story) => story.title.toLowerCase().includes(term));
    const anchor = asked === null ? (this.stories[0]?.id ?? null) : Number(asked);
    const listed = matching.filter((story) => anchor !== null && story.id <= anchor);
    return {
      items: listed.slice((page - 1) * pageSize, page * pageSize),
      page,
      pageSize,
      totalCount: listed.length,
      totalPages: Math.ceil(listed.length / pageSize),
      anchor,
      newerCount: matching.length - listed.length,
    };
  }
}

const PICTURE =
  '<svg xmlns="http://www.w3.org/2000/svg" width="192" height="108"><rect width="192" height="108" fill="#2a7f8a"/></svg>';

export const test = base.extend<{ feed: Feed }>({
  feed: [
    async ({ page }, use) => {
      const feed = new Feed(45);
      await page.route('**/api/stories?*', (route) =>
        feed.failing
          ? route.fulfill({ status: 503, json: { title: 'Service Unavailable' } })
          : route.fulfill({ json: feed.page(new URL(route.request().url()).searchParams) }),
      );
      // No event stream unless a test sends one: 204 tells the browser not to reconnect,
      // and the page falls back to checking on a timer.
      await page.route('**/api/stories/events', async (route) => {
        const events = await feed.events;
        return events === null
          ? route.fulfill({ status: 204 })
          : route.fulfill({
              contentType: 'text/event-stream',
              body: `retry: 600000

${events}`,
            });
      });
      // Half of the linked stories have a picture. The rest answer 404, as an article without one does.
      await page.route('**/api/stories/*/image', (route) => {
        const id = Number(new URL(route.request().url()).pathname.split('/').at(-2));
        return id % 3 === 1
          ? route.fulfill({ contentType: 'image/svg+xml', body: PICTURE })
          : route.fulfill({ status: 404 });
      });
      // Every story has the same small discussion: seven threads, the first with a reply.
      await page.route('**/api/stories/*/comments*', (route) => {
        const url = new URL(route.request().url());
        const storyId = Number(url.pathname.split('/').at(-2));
        const threads = Number(url.searchParams.get('threads') ?? 5);
        const comment = (id: number, replies: unknown[] = [], moreReplies = 0) => ({
          id,
          by: 'reader' + id,
          time: new Date(Date.now() - 3_600_000).toISOString(),
          text: ['Comment ' + id + ' on story ' + storyId + '.'],
          truncated: false,
          replies,
          moreReplies,
        });
        const items = Array.from({ length: Math.min(threads, 7) }, (_, index) =>
          index === 0 ? comment(1, [comment(100, [comment(1000)])], 3) : comment(index + 1),
        );
        return route.fulfill({ json: { storyId, total: 12, threads: 7, items } });
      });
      await use(feed);
    },
    // Every test gets the stub, including the ones that never change the feed.
    { auto: true },
  ],
});

export { expect } from '@playwright/test';
