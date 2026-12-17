import { Service, computed, effect, inject, linkedSignal, signal, untracked } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Subject, catchError, filter, map, merge, switchMap, timer } from 'rxjs';
import { StoriesApi } from '../data/stories-api';
import { Story, StoryPage } from '../data/story';
import { StoryEvents } from '../data/story-events';
import { ListViewStore } from './list-view-store';

const PAGE_SIZE = 20;
// How often to ask for new stories while the server's event stream is not connected.
const NEW_STORIES_CHECK_MS = 15_000;

// What the stream can say about a story: new counts, or a summary it did not have.
type News = Partial<Pick<Story, 'score' | 'comments' | 'summary'>>;
// The order it was heard in is kept, to tell what a page that lands later already includes.
type Heard = { readonly news: News; readonly order: number };

/**
 * Loads the page the view asks for and keeps it stable: every page is read as
 * the feed stood when the list started, and stories that arrive later are
 * counted and offered instead of shifting what is on screen. The server's event
 * stream says when to count again and carries new scores and comment counts,
 * which are shown at once because they move nothing. The front page has no "newer": it
 * is ranked, not dated, so it is read as it stands and only its counts are kept current.
 */
@Service({ autoProvided: false })
export class StoryFeed {
  private readonly api = inject(StoriesApi);
  private readonly view = inject(ListViewStore);
  private readonly events = inject(StoryEvents).events;

  // The newest story id the list started from. It lives in memory only, so a
  // reload starts again from the newest story.
  private readonly anchor = signal<number | null>(null);
  private readonly newer = signal(0);

  private readonly live = signal(false);
  private everOpened = false;
  // What the stream has said that the page on screen does not include yet, by story id.
  // The server forgets a story before it announces a change to it, so a page asked for
  // after an announcement already has that change, and what was heard is dropped when it lands.
  private readonly heard = signal<ReadonlyMap<number, Heard>>(new Map());
  private heardSoFar = 0;
  private heardWhenAsked = 0;
  private readonly countAgain = new Subject<void>();

  /** Matching stories that arrived after the list started. */
  readonly newerCount = this.newer.asReadonly();

  readonly stories = rxResource({
    params: () => ({
      feed: this.view.feed(),
      search: this.view.term(),
      page: this.view.page(),
      pageSize: PAGE_SIZE,
    }),
    // The anchor is read here, outside params, so adopting it does not refetch.
    stream: ({ params }) => {
      this.heardWhenAsked = this.heardSoFar;
      return this.api.getStories(
        params.feed === 'top'
          ? { feed: 'top', search: params.search, page: params.page, pageSize: params.pageSize }
          : {
              search: params.search,
              page: params.page,
              pageSize: params.pageSize,
              anchor: this.anchor() ?? undefined,
            },
      );
    },
  });

  // A resource drops its value while new params load; holding the last page
  // keeps the list and pager on screen instead of flashing back to "Loading".
  readonly latest = linkedSignal<StoryPage | undefined, StoryPage | undefined>({
    source: () => (this.stories.hasValue() ? this.stories.value() : undefined),
    computation: (fresh, previous) => fresh ?? previous?.value,
  });

  /** The stories on the current page, with whatever the stream has reported about them since. */
  readonly items = computed<readonly Story[]>(() => {
    const heard = this.heard();
    return (this.latest()?.items ?? []).map((story) => {
      const told = heard.get(story.id);
      return told ? { ...story, ...told.news } : story;
    });
  });

  constructor() {
    this.events.pipe(takeUntilDestroyed()).subscribe((event) => {
      switch (event.type) {
        case 'open':
          if (this.everOpened) {
            // Changes were missed while the stream was down, whether or not any had been
            // heard before. Start again from a fresh page.
            this.stories.reload();
          }
          this.everOpened = true;
          this.live.set(true);
          this.countAgain.next();
          break;
        case 'closed':
          this.live.set(false);
          break;
        case 'newest':
          this.countAgain.next();
          break;
        case 'story':
          this.hear(event.id, { score: event.score, comments: event.comments });
          break;
        case 'summary':
          this.hear(event.id, { summary: event.summary });
          break;
      }
    });

    // The feed changes under the reader. If the current page no longer exists
    // (the server answered for it and reported fewer pages), go to the last one.
    effect(() => {
      const result = this.latest();
      if (!result) {
        return;
      }
      const lastPage = Math.max(1, result.totalPages);
      if (result.page > lastPage) {
        untracked(() => this.view.correctPage(lastPage));
      }
    });

    // A page that has just landed already includes everything heard before it was asked for.
    effect(() => {
      if (this.stories.hasValue() && this.stories.value()) {
        const asked = untracked(() => this.heardWhenAsked);
        untracked(() =>
          this.heard.update((heard) =>
            [...heard.values()].some((told) => told.order <= asked)
              ? new Map([...heard].filter(([, told]) => told.order > asked))
              : heard,
          ),
        );
      }
    });

    effect(() => {
      const result = this.latest();
      // Read here so that changing lists ends the old reading at once, not when the next page lands.
      const feed = this.view.feed();
      if (!result) {
        return;
      }
      untracked(() => {
        if (feed !== 'newest') {
          // Leaving the newest list ends that reading of it. Coming back starts a new one.
          this.anchor.set(null);
          this.newer.set(0);
          return;
        }
        if (result.totalCount === 0 && result.newerCount > 0) {
          // Everything the anchor covered has gone, so there is nothing to keep stable.
          this.showNewer();
          return;
        }
        this.anchor.update((anchor) => anchor ?? result.anchor);
        this.newer.set(result.newerCount);
      });
    });

    // A reader who stays on one page would never learn about new stories. The stream
    // says when one arrives, and a timer stands in while the stream is down. One story
    // is requested because only the count is used.
    merge(
      this.countAgain,
      timer(NEW_STORIES_CHECK_MS, NEW_STORIES_CHECK_MS).pipe(filter(() => !this.live())),
    )
      .pipe(
        map(() => ({ search: this.view.term(), anchor: this.anchor() })),
        filter((asked) => asked.anchor !== null || this.askAgainWhenEmpty()),
        switchMap((asked) =>
          this.api
            .getStories({ search: asked.search, page: 1, pageSize: 1, anchor: asked.anchor! })
            .pipe(
              // A failed check is not worth an error on screen. The next one tries again.
              catchError(() => EMPTY),
              filter(() => asked.search === this.view.term() && asked.anchor === this.anchor()),
            ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (result.totalCount === 0 && result.newerCount > 0) {
          // Everything the list started from has gone, so there is nothing left to keep stable.
          this.showNewer();
        } else {
          this.newer.set(result.newerCount);
        }
      });
  }

  // An empty newest list has no story to count from, so the list itself is asked for again.
  // Always false, so the check for new stories that follows is skipped.
  private askAgainWhenEmpty(): false {
    if (
      this.view.feed() === 'newest' &&
      this.latest()?.totalCount === 0 &&
      !this.stories.isLoading()
    ) {
      this.stories.reload();
    }
    return false;
  }

  private hear(id: number, news: News) {
    // Only a story on screen, or on a page that is on its way, can use what was heard.
    // Anything else is read fresh when its page is asked for, so nothing piles up.
    const onScreen = this.latest()?.items.some((story) => story.id === id);
    if (!onScreen && !this.stories.isLoading()) {
      return;
    }
    const order = ++this.heardSoFar;
    this.heard.update((heard) =>
      new Map(heard).set(id, { news: { ...heard.get(id)?.news, ...news }, order }),
    );
  }

  /** Starts the list again from the newest story. */
  showNewer() {
    this.anchor.set(null);
    this.newer.set(0);
    if (this.view.page() === 1) {
      this.stories.reload();
    } else {
      this.view.goToPage(1);
    }
  }
}
