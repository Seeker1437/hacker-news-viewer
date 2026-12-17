import { Component, ElementRef, computed, inject, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { debounceTime } from 'rxjs';
import { MAX_SEARCH_LENGTH } from './state/list-view';
import { Layout, LayoutPreference } from './state/layout-preference';
import { ListViewStore } from './state/list-view-store';
import { StoryFeed } from './state/story-feed';
import { Pager } from './ui/pager';
import { StoryComments } from './ui/story-comments';
import { StoryItem } from './ui/story-item';
import { StoryMotion } from './ui/story-motion';

const SEARCH_DEBOUNCE_MS = 300;

@Component({
  selector: 'app-story-list',
  imports: [Pager, StoryComments, StoryItem],
  providers: [ListViewStore, StoryFeed],
  templateUrl: './story-list.html',
  styleUrl: './story-list.css',
})
export class StoryList {
  protected readonly view = inject(ListViewStore);
  protected readonly feed = inject(StoryFeed);
  protected readonly preference = inject(LayoutPreference);
  protected readonly motion = inject(StoryMotion);
  private readonly element: HTMLElement = inject(ElementRef).nativeElement;

  protected readonly maxSearchLength = MAX_SEARCH_LENGTH;
  // Shapes shown in place of the first page while it loads. Eight fills a wide screen's first rows.
  protected readonly placeholders = [1, 2, 3, 4, 5, 6, 7, 8];

  // What is in the box. It follows the applied term (Back and Forward change it)
  // but keeps the reader's own text while that text still means the same term.
  protected readonly search = linkedSignal<string, string>({
    source: this.view.term,
    computation: (term, previous) => (previous?.value.trim() === term ? previous.value : term),
  });

  constructor() {
    toObservable(this.search)
      .pipe(debounceTime(SEARCH_DEBOUNCE_MS), takeUntilDestroyed())
      .subscribe((text) => this.view.search(text));
  }

  /** The same stories in the other arrangement, brought in again where they now sit. */
  protected chooseLayout(layout: Layout) {
    if (layout !== this.preference.layout()) {
      const stories = [...this.element.querySelectorAll('li.card')];
      this.motion.rearrange(stories, () => this.preference.choose(layout));
    }
  }

  // The story whose comments are open. One at a time, and only while it is on this page.
  private readonly discussing = signal<number | null>(null);
  protected readonly discussed = computed(
    () => this.feed.items().find((story) => story.id === this.discussing()) ?? null,
  );

  protected toggleComments(storyId: number | null) {
    this.discussing.update((open) => (open === storyId ? null : storyId));
  }

  protected readonly firstRank = computed(() => {
    const result = this.feed.latest();
    return result ? (result.page - 1) * result.pageSize : 0;
  });

  protected readonly status = computed(() => {
    const result = this.feed.latest();
    if (this.feed.stories.error()) {
      return '';
    }
    if (!result || this.feed.stories.isLoading()) {
      return 'Loading stories…';
    }
    const term = this.view.term();
    if (result.totalCount === 0) {
      return term ? `No stories match “${term}”.` : 'No stories yet.';
    }
    const count = `${result.totalCount} ${result.totalCount === 1 ? 'story' : 'stories'}`;
    return term ? `${count} matching “${term}”` : count;
  });
}
