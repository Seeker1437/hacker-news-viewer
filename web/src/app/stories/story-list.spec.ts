import { Location } from '@angular/common';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, Subject, of, throwError } from 'rxjs';
import { StoriesApi } from './data/stories-api';
import { StoryEvent, StoryEvents } from './data/story-events';
import { StoriesQuery, Story, StoryPage } from './data/story';
import { StoryList } from './story-list';

const article: Story = {
  id: 101,
  title: 'An article',
  url: 'https://www.example.com/post',
  by: 'alice',
  time: '2026-12-11T10:00:00+00:00',
  score: 12,
  comments: 3,
  summary: null,
};
const askHn: Story = { ...article, id: 202, title: 'Ask HN: no link', url: null, by: null };

function pageOf(items: readonly Story[], page = 1, totalPages = 1): StoryPage {
  return {
    items,
    page,
    pageSize: 20,
    totalCount: items.length && totalPages * 20,
    totalPages,
    anchor: null,
    newerCount: 0,
  };
}

describe('StoryList', () => {
  let fixture: ComponentFixture<StoryList>;
  let el: HTMLElement;
  let location: Location;
  let pushed: ReturnType<typeof vi.spyOn>;
  let replaced: ReturnType<typeof vi.spyOn>;
  const getStories = vi.fn<(query: StoriesQuery) => Observable<StoryPage>>();
  const events = new Subject<StoryEvent>();

  // fixture.whenStable() hangs under fake timers once a debounce or request is
  // in flight, so change detection is driven by hand around the clock.
  async function settle(ms = 0) {
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(ms);
    fixture.detectChanges();
  }

  async function render() {
    fixture = TestBed.createComponent(StoryList);
    el = fixture.nativeElement;
    await settle();
  }

  async function type(text: string) {
    const input = el.querySelector('input')!;
    input.value = text;
    input.dispatchEvent(new Event('input'));
    await settle();
  }

  const button = (name: string) =>
    Array.from(el.querySelectorAll('button')).find((b) => b.textContent.trim() === name)!;
  const titles = () => Array.from(el.querySelectorAll('.title')).map((a) => a.textContent.trim());
  const status = () => el.querySelector('[role="status"]')!.textContent.trim();

  beforeEach(() => {
    vi.useFakeTimers();
    localStorage.clear();
    getStories.mockReset();
    getStories.mockImplementation(({ page }) => of(pageOf([article, askHn], page, 3)));
    TestBed.configureTestingModule({
      providers: [
        { provide: StoriesApi, useValue: { getStories } },
        { provide: StoryEvents, useValue: { events } },
      ],
    });
    location = TestBed.inject(Location);
    pushed = vi.spyOn(location, 'go');
    replaced = vi.spyOn(location, 'replaceState');
  });

  afterEach(() => vi.useRealTimers());

  it('requests the first page of 20 and renders titles linking to the articles', async () => {
    await render();

    expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: '', page: 1, pageSize: 20 });
    expect(titles()).toEqual(['An article', 'Ask HN: no link']);
    const link = el.querySelector<HTMLAnchorElement>('.title')!;
    expect(link.href).toBe('https://www.example.com/post');
    expect(link.target).toBe('_blank');
    expect(link.rel).toBe('noopener noreferrer');
    expect(el.querySelector('.foot')!.textContent).toContain('example.com');
    expect(el.querySelector('.foot')!.textContent).toContain('by alice');
    expect(status()).toBe('60 stories');
  });

  it('says "story" for a feed of one', async () => {
    getStories.mockReturnValue(of({ ...pageOf([article]), totalCount: 1 }));
    await render();

    expect(status()).toBe('1 story');
  });

  it('says so when the feed is empty and nothing was searched for', async () => {
    getStories.mockReturnValue(of(pageOf([], 1, 0)));
    await render();
    await settle(15_000);

    expect(status()).toBe('No stories yet.');
  });

  it('numbers the stories on from the earlier pages', async () => {
    await render();
    expect(el.querySelector('ol')!.start).toBe(1);

    button('Next').click();
    await settle();

    expect(el.querySelector('ol')!.start).toBe(21);
  });

  it('keeps the list on screen and says it is loading while another page is on its way', async () => {
    await render();
    getStories.mockReturnValue(new Subject<StoryPage>());

    button('Next').click();
    await settle();

    expect(status()).toBe('Loading stories…');
    expect(titles()).toEqual(['An article', 'Ask HN: no link']);
  });

  it('leaves what the reader is typing alone when the URL catches up', async () => {
    await render();

    await type('rust ');
    await settle(300);

    expect(location.path()).toBe('?q=rust');
    expect(el.querySelector('input')!.value).toBe('rust ');
  });

  it('links a story without a url to its Hacker News discussion and tags it', async () => {
    await render();

    const [withUrl, withoutUrl] = Array.from(el.querySelectorAll('app-story-item'));
    expect(withoutUrl.querySelector<HTMLAnchorElement>('.title')!.href).toBe(
      'https://news.ycombinator.com/item?id=202',
    );
    expect(withoutUrl.querySelector('.tag')!.textContent).toContain('discussion');
    expect(withoutUrl.querySelector('.host')!.textContent).toBe('news.ycombinator.com');
    expect(withUrl.querySelector('.tag')).toBeNull();
  });

  it('keeps story ages current while the page stays open', async () => {
    vi.setSystemTime(new Date('2026-12-11T10:05:00Z'));
    await render();
    const age = () => el.querySelector('time')!.textContent.trim();
    expect(age()).toBe('5 minutes ago');

    await settle(60_000);
    expect(age()).toBe('6 minutes ago');

    await settle(54 * 60_000);
    expect(age()).toBe('1 hour ago');
  });

  it('shows a loading status until the first page arrives', async () => {
    const response = new Subject<StoryPage>();
    getStories.mockReturnValue(response);
    await render();

    expect(status()).toBe('Loading stories…');

    response.next(pageOf([article]));
    await settle();
    expect(titles()).toEqual(['An article']);
  });

  it('debounces the search, then requests the term from page 1', async () => {
    await render();
    button('Next').click();
    await settle();
    getStories.mockClear();

    await type('ru');
    await type(' rust ');
    await settle(299);
    expect(getStories).not.toHaveBeenCalled();

    await settle(1);
    expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: 'rust', page: 1, pageSize: 20 });
    expect(el.textContent).toContain('Page 1 of 3');
    expect(status()).toBe('60 stories matching “rust”');
  });

  it('pages forward and back, disabling the buttons at the bounds', async () => {
    await render();
    expect(button('Previous').disabled).toBe(true);

    button('Next').click();
    await settle();
    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 2, pageSize: 20 });
    expect(el.textContent).toContain('Page 2 of 3');

    button('Next').click();
    await settle();
    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 3, pageSize: 20 });
    expect(button('Next').disabled).toBe(true);

    button('Previous').click();
    await settle();
    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 2, pageSize: 20 });
    expect(button('Previous').disabled).toBe(false);
  });

  it('reopens the search and page named in the URL', async () => {
    location.replaceState('/', 'q=rust&page=2');
    await render();
    await settle(300);

    expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: 'rust', page: 2, pageSize: 20 });
    expect(el.querySelector('input')!.value).toBe('rust');
    expect(el.textContent).toContain('Page 2 of 3');
  });

  it('rewrites the current history entry while searching and restores the box on Back', async () => {
    await render();
    button('Next').click();
    await settle();

    await type('rust');
    await settle(300);
    expect(location.path()).toBe('?q=rust');
    expect(pushed).toHaveBeenCalledOnce();
    expect(replaced).toHaveBeenCalledOnce();

    location.back();
    await settle(300);
    expect(el.querySelector('input')!.value).toBe('');
    expect(getStories).toHaveBeenLastCalledWith({ search: '', page: 1, pageSize: 20 });
  });

  it('caps the search box at the length the API accepts', async () => {
    await render();

    expect(el.querySelector('input')!.maxLength).toBe(100);
  });

  it('shows an empty state naming the term when nothing matches', async () => {
    getStories.mockReturnValue(of(pageOf([], 1, 0)));
    await render();
    await type('zzz');
    await settle(300);

    expect(status()).toBe('No stories match “zzz”.');
    expect(el.querySelector('.stories')).toBeNull();
    expect(el.querySelector('app-pager')).toBeNull();
  });

  it('offers a way back when a search matches nothing', async () => {
    getStories.mockImplementation(({ search }) =>
      of(search ? pageOf([], 1, 0) : pageOf([article, askHn])),
    );
    await render();
    await type('zzz');
    await settle(300);

    expect(el.querySelector('h2')!.textContent).toBe('Nothing matches that search');
    button('Clear search').click();
    await settle(300);

    expect(el.querySelector('input')!.value).toBe('');
    expect(titles()).toEqual(['An article', 'Ask HN: no link']);
    expect(el.querySelector('h2')).toBeNull();
  });

  it('explains an empty feed without offering to clear a search', async () => {
    getStories.mockReturnValue(of(pageOf([], 1, 0)));
    await render();

    expect(status()).toBe('No stories yet.');
    expect(el.querySelector('h2')!.textContent).toBe('No stories yet');
    expect(button('Clear search')).toBeUndefined();
  });

  it('holds the layout with placeholder cards until the first page arrives', async () => {
    const response = new Subject<StoryPage>();
    getStories.mockReturnValue(response);
    await render();

    const placeholders = el.querySelector('.stories')!;
    expect(placeholders.getAttribute('aria-hidden')).toBe('true');
    expect(placeholders.querySelectorAll('.ghost')).toHaveLength(8);
    expect(status()).toBe('Loading stories…');
    expect(el.querySelector('ol')).toBeNull();

    response.next(pageOf([article]));
    response.complete();
    await settle();

    expect(el.querySelector('.ghost')).toBeNull();
    expect(titles()).toEqual(['An article']);
  });

  it('keeps the cards, not placeholders, while another page loads', async () => {
    await render();
    getStories.mockReturnValue(new Subject<StoryPage>());

    button('Next').click();
    await settle();

    expect(el.querySelector('.ghost')).toBeNull();
    expect(titles()).toEqual(['An article', 'Ask HN: no link']);
    expect(el.querySelector('ol')!.getAttribute('aria-busy')).toBe('true');
  });

  describe('choosing a list', () => {
    const pressed = () =>
      Array.from(el.querySelectorAll('[aria-label="Stories"] button'))
        .filter((b) => b.getAttribute('aria-pressed') === 'true')
        .map((b) => b.textContent.trim());

    it('shows the newest stories by default, with the choice marked', async () => {
      await render();

      expect(pressed()).toEqual(['Newest']);
    });

    it('asks for the front page when Top is chosen, and puts it in the address', async () => {
      await render();
      getStories.mockClear();

      button('Top').click();
      await settle();

      expect(pressed()).toEqual(['Top']);
      expect(getStories).toHaveBeenCalledExactlyOnceWith({
        feed: 'top',
        search: '',
        page: 1,
        pageSize: 20,
      });
      expect(TestBed.inject(Location).path()).toBe('?feed=top');
    });
  });

  describe('layout', () => {
    const pressed = () =>
      Array.from(el.querySelectorAll('[aria-label="Layout"] button'))
        .filter((b) => b.getAttribute('aria-pressed') === 'true')
        .map((b) => b.textContent.trim());

    it('is a list by default, with the choice marked', async () => {
      await render();

      expect(el.querySelector('ol')!.className).toBe('stories list');
      expect(pressed()).toEqual(['List']);
    });

    it('switches to cards and back without asking for the stories again', async () => {
      await render();

      button('Cards').click();
      await settle();
      expect(el.querySelector('ol')!.className).toBe('stories cards');
      expect(pressed()).toEqual(['Cards']);

      button('List').click();
      await settle();
      expect(el.querySelector('ol')!.className).toBe('stories list');
      expect(getStories).toHaveBeenCalledTimes(1);
    });

    it('keeps the same stories in the same order in both layouts', async () => {
      await render();
      const inList = titles();

      button('Cards').click();
      await settle();

      expect(titles()).toEqual(inList);
      expect(el.querySelector('ol')!.start).toBe(1);
    });

    it('opens in the layout the reader chose last time', async () => {
      localStorage.setItem('hacker-news-viewer.layout', 'cards');
      await render();

      expect(el.querySelector('ol')!.className).toBe('stories cards');
    });

    it('lays out the loading placeholders the same way', async () => {
      getStories.mockReturnValue(new Subject<StoryPage>());
      await render();
      expect(el.querySelector('.stories')!.className).toBe('stories list');

      button('Cards').click();
      await settle();
      expect(el.querySelector('.stories')!.className).toBe('stories cards');
    });
  });

  it('shows new counts on a story as the server reports them', async () => {
    await render();
    const counts = () =>
      Array.from(el.querySelectorAll('.stats')).map((s) =>
        s.textContent.replace(/\s+/g, ' ').trim(),
      );
    expect(counts()[0]).toBe('12 points 3 comments');

    events.next({ type: 'story', id: 101, score: 13, comments: 4 });
    await settle();

    expect(counts()).toEqual(['13 points 4 comments', '12 points 3 comments']);
  });

  it('shows an error with a Retry button that requests again', async () => {
    getStories.mockReturnValueOnce(throwError(() => new Error('503')));
    await render();

    expect(el.querySelector('[role="alert"]')!.textContent).toContain('Couldn’t load stories');
    expect(el.querySelector('.stories')).toBeNull();
    expect(status()).toBe('');

    button('Retry').click();
    await settle();

    expect(getStories).toHaveBeenCalledTimes(2);
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(titles()).toEqual(['An article', 'Ask HN: no link']);
  });

  describe('when new stories arrive', () => {
    const anchored = (page: number, newerCount = 0): StoryPage => ({
      ...pageOf([article, askHn], page, 3),
      anchor: 202,
      newerCount,
    });
    const showNew = () =>
      Array.from(el.querySelectorAll('button')).find((b) => b.textContent.includes('new'));

    beforeEach(() => {
      getStories.mockImplementation(({ page }) => of(anchored(page)));
    });

    it('checks every 15 seconds and offers the new stories without touching the list', async () => {
      await render();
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
      expect(showNew()!.textContent.trim()).toBe('Show 3 new stories');
      expect(titles()).toEqual(['An article', 'Ask HN: no link']);
    });

    it('says "story" for a single new one', async () => {
      getStories.mockReturnValue(of(anchored(1, 1)));
      await render();

      expect(showNew()!.textContent.trim()).toBe('Show 1 new story');
    });

    it('starts again from the newest story when the reader asks for the new ones', async () => {
      getStories.mockReturnValueOnce(of(anchored(1, 2)));
      await render();
      getStories.mockClear();
      const newest: Story = { ...article, id: 303, title: 'Just in' };
      getStories.mockReturnValue(of({ ...pageOf([newest, article], 1, 3), anchor: 303 }));

      showNew()!.click();
      await settle();

      expect(getStories).toHaveBeenCalledExactlyOnceWith({ search: '', page: 1, pageSize: 20 });
      expect(titles()).toEqual(['Just in', 'An article']);
      expect(showNew()).toBeUndefined();

      button('Next').click();
      await settle();
      expect(getStories).toHaveBeenLastCalledWith({
        search: '',
        page: 2,
        pageSize: 20,
        anchor: 303,
      });
    });

    it('hides the offer at once when the reader takes it', async () => {
      getStories.mockReturnValueOnce(of(anchored(1, 2)));
      await render();
      getStories.mockReturnValue(new Subject<StoryPage>());

      showNew()!.click();
      await settle();

      expect(showNew()).toBeUndefined();
    });
  });
});
