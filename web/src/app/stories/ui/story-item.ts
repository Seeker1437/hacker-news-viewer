import { NgOptimizedImage } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, output } from '@angular/core';
import { Clock } from '../../core/clock';
import { Story } from '../data/story';
import { timeAgo } from '../../core/time-ago';

@Component({
  selector: 'app-story-item',
  imports: [NgOptimizedImage],
  templateUrl: './story-item.html',
  styleUrl: './story-item.css',
})
export class StoryItem {
  private readonly clock = inject(Clock);

  readonly story = input.required<Story>();
  /** Set for the first stories on screen, so their pictures load ahead of the rest. */
  readonly priority = input(false);
  /** Its comments are open on the page. */
  readonly discussing = input(false);
  /** The reader asked to see, or to put away, its comments here. */
  readonly discuss = output<void>();

  protected readonly discussionUrl = computed(
    () => `https://news.ycombinator.com/item?id=${this.story().id}`,
  );
  protected readonly host = computed(() => hostOf(this.story().url));
  protected readonly age = computed(() => timeAgo(this.story().time, this.clock.now()));
  /** The exact time, for a reader who hovers over the relative one. */
  protected readonly posted = computed(() => new Date(this.story().time).toLocaleString());

  // What fills the frame when there is no picture: the site's initial, on a colour that
  // stays the same for that site from one visit to the next.
  protected readonly monogram = computed(() => (this.host() ?? '').charAt(0).toUpperCase());
  protected readonly tint = computed(() => 1 + (hash(this.host() ?? '') % TINTS));

  // Only a story with a link can have a picture. The server answers 404 when the
  // article offers none, and the frame then stays empty instead of showing a broken image.
  // The address is worked out apart from the story, so new counts for the same story do
  // not bring back a picture that has already failed.
  private readonly picture = computed(() =>
    this.story().url ? `/api/stories/${this.story().id}/image` : null,
  );
  protected readonly imageUrl = linkedSignal(() => this.picture());

  /** A plain click shows the comments here. Any other kind still opens Hacker News, as a link does. */
  protected toggleComments(event: MouseEvent) {
    if (event.button === 0 && !(event.ctrlKey || event.metaKey || event.shiftKey || event.altKey)) {
      event.preventDefault();
      this.discuss.emit();
    }
  }
}

const TINTS = 4;

function hash(text: string): number {
  let sum = 0;
  for (const character of text) {
    sum = (sum * 31 + character.codePointAt(0)!) % 1_000_003;
  }
  return sum;
}

function hostOf(url: string | null): string | null {
  if (!url || !URL.canParse(url)) {
    return null;
  }
  return new URL(url).hostname.replace(/^www\./, '');
}
