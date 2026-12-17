import { Service } from '@angular/core';
import { Observable } from 'rxjs';

/** What the server's event stream can tell the page. */
export type StoryEvent =
  | { readonly type: 'open' }
  | { readonly type: 'closed' }
  /** A story newer than any before has arrived. */
  | { readonly type: 'newest' }
  | {
      readonly type: 'story';
      readonly id: number;
      readonly score: number;
      readonly comments: number;
    }
  /** The server has read how an article describes itself, for a story that had no summary. */
  | { readonly type: 'summary'; readonly id: number; readonly summary: string };

// The browser retries a dropped connection by itself, but gives up for good when the server
// answers with an error, as it does during a restart or when every place is taken.
const FIRST_RETRY_MS = 2_000;
const LONGEST_RETRY_MS = 60_000;

@Service()
export class StoryEvents {
  /**
   * The server's stream of changes. Subscribing opens the connection and unsubscribing
   * closes it. A lost connection is opened again, so "closed" may be followed by "open".
   */
  readonly events = new Observable<StoryEvent>((subscriber) => {
    let source: EventSource;
    let retry: ReturnType<typeof setTimeout> | undefined;
    let retryAfter = FIRST_RETRY_MS;

    const connect = () => {
      source = new EventSource('/api/stories/events');
      source.addEventListener('open', () => {
        retryAfter = FIRST_RETRY_MS;
        subscriber.next({ type: 'open' });
      });
      source.addEventListener('error', () => {
        subscriber.next({ type: 'closed' });
        if (source.readyState === EventSource.CLOSED) {
          retry = setTimeout(connect, retryAfter);
          retryAfter = Math.min(retryAfter * 2, LONGEST_RETRY_MS);
        }
      });
      source.addEventListener('newest', () => subscriber.next({ type: 'newest' }));
      source.addEventListener('story', (message) => {
        const change = storyChange(message.data);
        if (change) {
          subscriber.next(change);
        }
      });
      source.addEventListener('summary', (message) => {
        const found = summaryFound(message.data);
        if (found) {
          subscriber.next(found);
        }
      });
    };

    connect();
    return () => {
      clearTimeout(retry);
      source.close();
    };
  });
}

function fields(data: string): Record<string, unknown> {
  try {
    return (JSON.parse(data) ?? {}) as Record<string, unknown>;
  } catch {
    return {};
  }
}

function summaryFound(data: string): StoryEvent | null {
  const { id, summary } = fields(data);
  return Number.isSafeInteger(id) && typeof summary === 'string' && summary.trim()
    ? { type: 'summary', id: id as number, summary }
    : null;
}

function storyChange(data: string): StoryEvent | null {
  const { id, score, comments } = fields(data);
  return [id, score, comments].every(Number.isSafeInteger)
    ? { type: 'story', id: id as number, score: score as number, comments: comments as number }
    : null;
}
