import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { Observable, Subject, of, throwError } from 'rxjs';
import { StoriesApi } from '../data/stories-api';
import { StoriesQuery, Story, StoryPage } from '../data/story';
import { StoryEvent, StoryEvents } from '../data/story-events';
import { ListViewStore } from './list-view-store';
import { StoryFeed } from './story-feed';

const first: Story = {
  id: 101,
  title: 'First',
  url: null,
  by: null,
  time: '2026-12-11T10:00:00Z',
  score: 1,
  comments: 0,
  summary: null,
};
const second: Story = { ...first, id: 202, title: 'Second' };

function anchored(page: number, newerCount = 0): StoryPage {
  return {
    items: [first, second],
    page,
    pageSize: 20,
    totalCount: 60,
    totalPages: 3,
    anchor: 202,
    newerCount,
  };
}

describe('StoryFeed', () => {
  let feed: StoryFeed;
  let view: ListViewStore;
  const getStories = vi.fn<(query: StoriesQuery) => Observable<StoryPage>>();
  let events: Subject<StoryEvent>;

  async function settle(ms = 0) {
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(ms);
    TestBed.tick();
  }

  async function start() {
    feed = TestBed.inject(StoryFeed);
    view = TestBed.inject(ListViewStore);
    await settle();
  }

  const titles = () => feed.latest()?.items.map((story) => story.title);

  beforeEach(() => {
    vi.useFakeTimers();
    getStories.mockReset();
    getStories.mockImplementation(({ page }) => of(anchored(page)));
    TestBed.configureTestingModule({
      providers: [
        ListViewStore,
        StoryFeed,
        { provide: StoriesApi, useValue: { getStories } },
        { provide: StoryEvents, useValue: { events: (events = new Subject()) } },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());

  it('loads the first page of 20 from the newest story', async () => {
    await start();

    expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: '', page: 1, pageSize: 20 });
    expect(titles()).toEqual(['First', 'Second']);
    expect(feed.newerCount()).toBe(0);
  });

  it('has no page until the first one arrives', async () => {
    const response = new Subject<StoryPage>();
    getStories.mockReturnValue(response);
    await start();

    expect(feed.latest()).toBeUndefined();
    expect(feed.stories.isLoading()).toBe(true);

    response.next(anchored(1));
    await settle();
    expect(titles()).toEqual(['First', 'Second']);
  });

  it('asks for later pages as the feed stood when the list started', async () => {
    await start();

    view.goToPage(2);
    await settle();

    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 2, pageSize: 20, anchor: 202 });
    expect(getStories).toHaveBeenCalledTimes(2);
  });

  it('keeps the anchor across a new search', async () => {
    await start();

    view.search('rust');
    await settle();

    expect(getStories).toHaveBeenLastCalledWith({
      search: 'rust',
      page: 1,
      pageSize: 20,
      anchor: 202,
    });
  });

  it('holds the last page while the next one loads', async () => {
    await start();
    getStories.mockReturnValue(new Subject<StoryPage>());

    view.goToPage(2);
    await settle();

    expect(feed.stories.isLoading()).toBe(true);
    expect(feed.latest()!.page).toBe(1);
  });

  it('ignores a stale response that arrives after a newer request', async () => {
    await start();
    const forTwo = new Subject<StoryPage>();
    const forThree = new Subject<StoryPage>();
    getStories.mockReturnValueOnce(forTwo).mockReturnValueOnce(forThree);

    view.goToPage(2);
    await settle();
    view.goToPage(3);
    await settle();
    forThree.next(anchored(3));
    forTwo.next(anchored(2));
    await settle();

    expect(forTwo.observed).toBe(false);
    expect(feed.latest()!.page).toBe(3);
  });

  it('reports a failed load and loads again on reload', async () => {
    getStories.mockReturnValueOnce(throwError(() => new Error('503')));
    await start();
    expect(feed.stories.error()).toBeDefined();
    expect(feed.latest()).toBeUndefined();

    feed.stories.reload();
    await settle();

    expect(feed.stories.error()).toBeUndefined();
    expect(titles()).toEqual(['First', 'Second']);
  });

  it('moves to the last page when the feed shrinks under the reader', async () => {
    await start();
    getStories.mockImplementation(({ page }) =>
      of({ ...anchored(page), items: page === 1 ? [first] : [], totalCount: 1, totalPages: 1 }),
    );

    view.goToPage(2);
    await settle();
    await settle();

    expect(view.page()).toBe(1);
    expect(titles()).toEqual(['First']);
    expect(TestBed.inject(Location).path()).toBe('');
  });

  it('asks for an empty feed again, since it has no story to count new ones from', async () => {
    const query = { search: '', page: 1, pageSize: 20, anchor: undefined };
    getStories.mockReturnValue(
      of({ ...anchored(1), items: [], totalCount: 0, totalPages: 0, anchor: null }),
    );
    await start();
    expect(getStories).toHaveBeenCalledExactlyOnceWith(query);

    getStories.mockImplementation(({ page }) => of(anchored(page)));
    await settle(15_000);

    expect(view.page()).toBe(1);
    expect(getStories).toHaveBeenLastCalledWith(query);
    expect(titles()).toEqual(['First', 'Second']);
  });

  it('starts again when a check finds that every story it began from has gone', async () => {
    await start();
    getStories.mockClear();
    getStories.mockReturnValueOnce(
      of({ ...anchored(1, 5), items: [], totalCount: 0, totalPages: 0 }),
    );

    await settle(15_000);

    expect(getStories).toHaveBeenLastCalledWith({
      search: '',
      page: 1,
      pageSize: 20,
      anchor: undefined,
    });
    expect(feed.newerCount()).toBe(0);
  });

  it('checks every 15 seconds and counts the new stories without touching the list', async () => {
    await start();
    getStories.mockClear();
    getStories.mockReturnValue(of({ ...anchored(1, 3), items: [] }));

    await settle(14_999);
    expect(getStories).not.toHaveBeenCalled();

    await settle(1);
    expect(getStories).toHaveBeenCalledExactlyOnceWith({
      search: '',
      page: 1,
      pageSize: 1,
      anchor: 202,
    });
    expect(feed.newerCount()).toBe(3);
    expect(titles()).toEqual(['First', 'Second']);

    getStories.mockReturnValue(of({ ...anchored(1, 5), items: [] }));
    await settle(15_000);
    expect(feed.newerCount()).toBe(5);
  });

  it('checks for the applied search term', async () => {
    await start();
    view.search('rust');
    await settle();

    await settle(15_000);

    expect(getStories).toHaveBeenLastCalledWith({
      search: 'rust',
      page: 1,
      pageSize: 1,
      anchor: 202,
    });
  });

  it('takes the count of new stories from a loaded page too', async () => {
    getStories.mockReturnValue(of(anchored(1, 4)));
    await start();

    expect(feed.newerCount()).toBe(4);
  });

  it('starts again from the newest story when asked on page 1', async () => {
    getStories.mockReturnValueOnce(of(anchored(1, 2)));
    await start();
    getStories.mockClear();
    getStories.mockImplementation(({ page }) => of({ ...anchored(page), anchor: 303 }));

    feed.showNewer();
    await settle();

    expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: '', page: 1, pageSize: 20 });
    expect(feed.newerCount()).toBe(0);

    view.goToPage(2);
    await settle();
    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 2, pageSize: 20, anchor: 303 });
  });

  it('returns to page 1 when asked from a later page', async () => {
    getStories.mockImplementation(({ page }) => of(anchored(page, 4)));
    await start();
    view.goToPage(2);
    await settle();
    getStories.mockClear();

    feed.showNewer();
    await settle();

    expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: '', page: 1, pageSize: 20 });
    expect(view.page()).toBe(1);
  });

  it('drops the count at once, before the newest page arrives', async () => {
    getStories.mockReturnValueOnce(of(anchored(1, 2)));
    await start();
    getStories.mockReturnValue(new Subject<StoryPage>());

    feed.showNewer();

    expect(feed.newerCount()).toBe(0);
  });

  it('starts again by itself when nothing the anchor covered is left', async () => {
    await start();
    getStories.mockImplementation(({ page, anchor }) =>
      of(
        anchor === 202
          ? { ...anchored(page), items: [], totalCount: 0, totalPages: 0, newerCount: 500 }
          : { ...anchored(page), anchor: 909 },
      ),
    );

    view.goToPage(2);
    await settle();
    await settle();

    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 1, pageSize: 20 });
    expect(view.page()).toBe(1);
    expect(feed.newerCount()).toBe(0);

    view.goToPage(2);
    await settle();
    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 2, pageSize: 20, anchor: 909 });
  });

  it('ignores a check that answers after the search changed', async () => {
    await start();
    const check = new Subject<StoryPage>();
    getStories.mockReturnValueOnce(check);
    await settle(15_000);

    view.search('rust');
    await settle();
    check.next(anchored(1, 7));
    await settle();

    expect(feed.newerCount()).toBe(0);
  });

  it('ignores a check that answers after the list started again', async () => {
    getStories.mockReturnValueOnce(of(anchored(1, 2)));
    await start();
    const check = new Subject<StoryPage>();
    getStories.mockReturnValueOnce(check);
    await settle(15_000);
    getStories.mockReturnValue(of({ ...anchored(1), anchor: 303 }));

    feed.showNewer();
    await settle();
    check.next(anchored(1, 7));
    await settle();

    expect(feed.newerCount()).toBe(0);
  });

  it('stays quiet when a check fails and tries again next time', async () => {
    await start();
    getStories.mockReturnValue(throwError(() => new Error('503')));

    await settle(15_000);
    expect(feed.stories.error()).toBeUndefined();
    expect(titles()).toEqual(['First', 'Second']);

    getStories.mockReturnValue(of(anchored(1, 2)));
    await settle(15_000);
    expect(feed.newerCount()).toBe(2);
  });

  describe('with the server event stream', () => {
    const check = { search: '', page: 1, pageSize: 1, anchor: 202 };
    const scores = () => feed.items().map((story) => story.score);

    it('lists the loaded page untouched until the stream reports something', async () => {
      await start();

      expect(feed.items()).toEqual([first, second]);
      expect(feed.items()[0]).toBe(first);
    });

    it('lists nothing before the first page arrives', async () => {
      getStories.mockReturnValue(new Subject<StoryPage>());
      await start();

      expect(feed.items()).toEqual([]);
    });

    it('shows the counts the stream reports for a story on the page', async () => {
      await start();

      events.next({ type: 'story', id: 202, score: 7, comments: 3 });

      expect(feed.items()).toEqual([first, { ...second, score: 7, comments: 3 }]);
      expect(feed.items()[0]).toBe(first);
    });

    it('shows a summary the stream reports, and keeps counts reported before and after it', async () => {
      await start();

      events.next({ type: 'story', id: 202, score: 7, comments: 3 });
      events.next({ type: 'summary', id: 202, summary: 'What it says.' });
      events.next({ type: 'story', id: 202, score: 8, comments: 3 });

      expect(feed.items()[1]).toEqual({
        ...second,
        score: 8,
        comments: 3,
        summary: 'What it says.',
      });
      expect(getStories).toHaveBeenCalledTimes(1);
    });

    it('keeps the latest of several reports and does not ask the API again', async () => {
      await start();

      events.next({ type: 'story', id: 101, score: 2, comments: 0 });
      events.next({ type: 'story', id: 101, score: 3, comments: 1 });
      await settle();

      expect(feed.items()[0]).toEqual({ ...first, score: 3, comments: 1 });
      expect(getStories).toHaveBeenCalledTimes(1);
    });

    it('trusts a page that lands later over what was heard before it was asked for', async () => {
      // The server forgets a story before announcing its change, so a later page has it,
      // and may have something newer still.
      getStories.mockImplementation(({ page }) =>
        of({ ...anchored(page), items: page === 1 ? [first] : [{ ...second, score: 12 }] }),
      );
      await start();

      events.next({ type: 'story', id: 101, score: 5, comments: 0 });
      events.next({ type: 'story', id: 202, score: 9, comments: 0 });
      expect(scores()).toEqual([5]);
      view.goToPage(2);
      await settle();

      expect(scores()).toEqual([12]);
      view.goToPage(1);
      await settle();
      expect(scores()).toEqual([1]);
    });

    it('keeps what is heard while a page is on its way, for a story on that page', async () => {
      const landing = new Subject<StoryPage>();
      await start();
      getStories.mockReturnValue(landing);
      view.goToPage(2);
      await settle();

      events.next({ type: 'story', id: 202, score: 9, comments: 0 });
      landing.next({ ...anchored(2), items: [second] });
      landing.complete();
      await settle();

      expect(scores()).toEqual([9]);
    });

    it('does not disturb the count of new stories when a story changes', async () => {
      getStories.mockImplementation(({ page }) => of(anchored(page, 4)));
      await start();
      getStories.mockImplementation(({ page }) => of(anchored(page, 6)));
      events.next({ type: 'newest' });
      await settle();
      expect(feed.newerCount()).toBe(6);

      events.next({ type: 'story', id: 101, score: 2, comments: 0 });
      await settle();

      expect(feed.newerCount()).toBe(6);
    });

    it('counts new stories as soon as the stream says one arrived', async () => {
      await start();
      getStories.mockClear();
      getStories.mockImplementation(({ page }) => of(anchored(page, 2)));

      events.next({ type: 'newest' });
      await settle();

      expect(getStories).toHaveBeenCalledExactlyOnceWith(check);
      expect(feed.newerCount()).toBe(2);
      expect(titles()).toEqual(['First', 'Second']);
    });

    it('counts once when the stream opens, to catch what arrived before it did', async () => {
      await start();
      getStories.mockClear();

      events.next({ type: 'open' });
      await settle();

      expect(getStories).toHaveBeenCalledExactlyOnceWith(check);
    });

    it('stops checking on a timer while the stream is open', async () => {
      await start();
      events.next({ type: 'open' });
      await settle();
      getStories.mockClear();

      await settle(60_000);

      expect(getStories).not.toHaveBeenCalled();
    });

    it('checks on a timer again while the stream is down', async () => {
      await start();
      events.next({ type: 'open' });
      events.next({ type: 'closed' });
      await settle();
      getStories.mockClear();

      await settle(15_000);

      expect(getStories).toHaveBeenCalledExactlyOnceWith(check);
    });

    it('loads the page afresh when the stream reopens after reporting counts', async () => {
      await start();
      events.next({ type: 'open' });
      events.next({ type: 'story', id: 101, score: 5, comments: 0 });
      events.next({ type: 'closed' });
      await settle();
      expect(scores()).toEqual([5, 1]);
      getStories.mockClear();
      getStories.mockImplementation(({ page }) =>
        of({ ...anchored(page), items: [{ ...first, score: 8 }, second] }),
      );

      events.next({ type: 'open' });
      await settle();

      expect(scores()).toEqual([8, 1]);
      expect(getStories).toHaveBeenCalledWith({ search: '', page: 1, pageSize: 20, anchor: 202 });
    });

    it('does not load the page again when the stream opens for the first time', async () => {
      await start();
      getStories.mockClear();

      events.next({ type: 'open' });
      await settle();

      expect(getStories).toHaveBeenCalledExactlyOnceWith(check);
    });

    it('loads the page afresh when the stream reopens, even with nothing reported before', async () => {
      await start();
      events.next({ type: 'open' });
      events.next({ type: 'closed' });
      await settle();
      getStories.mockClear();
      getStories.mockImplementation(({ page }) =>
        of({ ...anchored(page), items: [{ ...first, score: 8 }, second] }),
      );

      events.next({ type: 'open' });
      await settle();

      // A change made while the stream was down was never announced to this page.
      expect(scores()).toEqual([8, 1]);
      expect(getStories).toHaveBeenCalledWith({ search: '', page: 1, pageSize: 20, anchor: 202 });
    });

    it('stops listening when it is destroyed', async () => {
      await start();
      expect(events.observed).toBe(true);

      TestBed.resetTestingModule();

      expect(events.observed).toBe(false);
    });
  });

  describe('on the front page', () => {
    const ranked: StoryPage = { ...anchored(1), anchor: null };

    beforeEach(() => {
      getStories.mockImplementation(({ feed, page }) =>
        of(feed === 'top' ? ranked : anchored(page, 4)),
      );
    });

    it('asks for the front page by name, with no anchor', async () => {
      await start();
      getStories.mockClear();

      view.chooseFeed('top');
      await settle();

      expect(getStories).toHaveBeenCalledExactlyOnceWith({
        feed: 'top',
        search: '',
        page: 1,
        pageSize: 20,
      });
      expect(getStories.mock.calls[0][0]).not.toHaveProperty('anchor');
    });

    it('drops the count of new stories at once and never checks for more', async () => {
      await start();
      expect(feed.newerCount()).toBe(4);
      const response = new Subject<StoryPage>();
      getStories.mockReturnValue(response);

      view.chooseFeed('top');
      await settle();
      expect(feed.newerCount()).toBe(0);

      response.next(ranked);
      getStories.mockClear();
      events.next({ type: 'newest' });
      await settle(60_000);

      expect(getStories).not.toHaveBeenCalled();
      expect(feed.newerCount()).toBe(0);
    });

    it('still shows the counts the stream reports', async () => {
      await start();
      view.chooseFeed('top');
      await settle();

      events.next({ type: 'story', id: 101, score: 50, comments: 9 });

      expect(feed.items()[0]).toEqual({ ...first, score: 50, comments: 9 });
    });

    it('starts a new reading of the newest list on the way back', async () => {
      await start();
      view.chooseFeed('top');
      await settle();
      getStories.mockClear();

      view.chooseFeed('newest');
      await settle();

      expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: '', page: 1, pageSize: 20 });
      expect(feed.newerCount()).toBe(4);
    });
  });

  it('stops checking when it is destroyed', async () => {
    await start();
    getStories.mockClear();

    TestBed.resetTestingModule();
    await vi.advanceTimersByTimeAsync(30_000);

    expect(getStories).not.toHaveBeenCalled();
  });
});
