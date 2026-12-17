import { Location } from '@angular/common';
import { DestroyRef, Service, computed, effect, inject, signal, untracked } from '@angular/core';
import { Feed, ListView, queryFromView, viewFromQuery } from './list-view';

/**
 * The list, the applied search term and the page, mirrored in the URL so a reload or a
 * shared link reopens the same view. They are one value because they change together.
 */
@Service({ autoProvided: false })
export class ListViewStore {
  private readonly location = inject(Location);

  private readonly view = signal<ListView>(viewFromQuery(this.urlQuery()));
  // Only the pager adds a history entry; every other change rewrites the current one.
  private pushNextUrl = false;

  readonly feed = computed(() => this.view().feed);
  readonly term = computed(() => this.view().term);
  readonly page = computed(() => this.view().page);

  constructor() {
    // Keeps the URL in step with the view. The first run also rewrites a URL
    // that arrived with unusable or unknown arguments into its clean form.
    effect(() => {
      const query = queryFromView(this.view());
      const push = this.pushNextUrl;
      this.pushNextUrl = false;
      untracked(() => {
        if (query === this.urlQuery()) {
          return;
        }
        const path = this.location.path().split('?')[0] || '/';
        if (push) {
          this.location.go(path, query);
        } else {
          this.location.replaceState(path, query);
        }
      });
    });

    // Back and Forward change the URL without going through the view.
    const stopListening = this.location.onUrlChange(() =>
      this.view.set(viewFromQuery(this.urlQuery())),
    );
    inject(DestroyRef).onDestroy(stopListening);
  }

  /** Applies what the reader typed as the search term, starting again from page 1. */
  search(text: string) {
    const term = text.trim();
    if (term !== this.view().term) {
      this.view.update((view) => ({ ...view, term, page: 1 }));
    }
  }

  /** The reader chose the other list, so Back should return to the one they left. The search stays. */
  chooseFeed(feed: Feed) {
    if (feed !== this.view().feed) {
      this.pushNextUrl = true;
      this.view.update((view) => ({ ...view, feed, page: 1 }));
    }
  }

  /** The reader chose a page, so Back should return to the one they left. */
  goToPage(page: number) {
    this.pushNextUrl = true;
    this.view.update((view) => ({ ...view, page }));
  }

  /** Moves off a page that no longer exists, without leaving it in history. */
  correctPage(page: number) {
    this.view.update((view) => ({ ...view, page }));
  }

  private urlQuery(): string {
    return this.location.path().split('?')[1] ?? '';
  }
}
