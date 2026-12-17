import { Service, signal } from '@angular/core';

export type Layout = 'list' | 'cards';

const KEY = 'hacker-news-viewer.layout';

/** How the reader likes the stories laid out. It is theirs, so it is kept in this browser and not in the URL. */
@Service()
export class LayoutPreference {
  private readonly chosen = signal<Layout>(stored());

  readonly layout = this.chosen.asReadonly();

  choose(layout: Layout) {
    this.chosen.set(layout);
    try {
      localStorage.setItem(KEY, layout);
    } catch {
      // Storage can be full or switched off. The choice still holds for this visit.
    }
  }
}

function stored(): Layout {
  try {
    return localStorage.getItem(KEY) === 'cards' ? 'cards' : 'list';
  } catch {
    return 'list';
  }
}
