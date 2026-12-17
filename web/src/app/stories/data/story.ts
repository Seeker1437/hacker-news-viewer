export interface Story {
  readonly id: number;
  readonly title: string;
  readonly url: string | null;
  readonly by: string | null;
  readonly time: string;
  /** Points on Hacker News. */
  readonly score: number;
  readonly comments: number;
  /**
   * A short plain-text excerpt: what the author wrote, or failing that how the article
   * describes itself, once the server has read it. Never HTML.
   */
  readonly summary: string | null;
}

export interface StoryPage {
  readonly items: readonly Story[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly totalPages: number;
  /** The newest story id this list started from. Null when the feed is empty, and always on the front page. */
  readonly anchor: number | null;
  /** Matching stories that arrived after the anchor. They are counted, not listed. */
  readonly newerCount: number;
}

export interface StoriesQuery {
  /** Leave out for the newest stories. */
  readonly feed?: 'newest' | 'top';
  readonly search: string;
  readonly page: number;
  readonly pageSize: number;
  /** Pages the feed as it stood at this story id. Leave out to start from the newest story. */
  readonly anchor?: number;
}
