// The API rejects a longer search with a 400, so neither the box nor the URL may supply one.
export const MAX_SEARCH_LENGTH = 100;

/** Which Hacker News list is shown: every new story, or the front page in its ranking. */
export type Feed = 'newest' | 'top';

/** What the reader is looking at: the list, the applied search term and the 1-based page. */
export interface ListView {
  readonly feed: Feed;
  readonly term: string;
  readonly page: number;
}

// Nine digits keeps the page inside the API's 32-bit range.
const PAGE = /^[1-9]\d{0,8}$/;

/**
 * Reads a view from a URL query string. Only `feed`, `q` and `page` are read; anything
 * else is ignored, and a value the API would reject falls back to its default.
 */
export function viewFromQuery(query: string): ListView {
  const params = new URLSearchParams(query);
  const term = (params.get('q') ?? '').trim().slice(0, MAX_SEARCH_LENGTH).trim();
  const page = params.get('page') ?? '';
  const feed: Feed = params.get('feed') === 'top' ? 'top' : 'newest';
  return { feed, term, page: PAGE.test(page) ? Number(page) : 1 };
}

/** Writes a view as a query string, leaving defaults out so the plain URL stays plain. */
export function queryFromView({ feed, term, page }: ListView): string {
  const params = new URLSearchParams();
  if (feed !== 'newest') {
    params.set('feed', feed);
  }
  if (term) {
    params.set('q', term);
  }
  if (page > 1) {
    params.set('page', String(page));
  }
  return params.toString();
}
