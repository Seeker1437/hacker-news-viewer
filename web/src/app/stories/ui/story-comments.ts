import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  ElementRef,
  booleanAttribute,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  output,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { CommentPage } from '../data/comment';
import { StoriesApi } from '../data/stories-api';
import { Story } from '../data/story';
import { CommentThread } from './comment-thread';

const FIRST_THREADS = 5;
const MORE_THREADS = 10;
// The server reads no more than this for one story. The rest are on Hacker News.
const MOST_THREADS = 30;

/**
 * The top of a story's discussion: under its row in the list, or in a sheet over the cards.
 * A new comment count for the story, which the list hears as it happens, reads it again.
 */
@Component({
  selector: 'app-story-comments',
  imports: [CommentThread, NgTemplateOutlet],
  templateUrl: './story-comments.html',
  styleUrl: './story-comments.css',
})
export class StoryComments {
  private readonly api = inject(StoriesApi);

  readonly story = input.required<Story>();
  /** Shown as a sheet over the page instead of in place. */
  readonly sheet = input(false, { transform: booleanAttribute });
  readonly closed = output<void>();

  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  private readonly threads = linkedSignal({
    source: () => this.story().id,
    computation: () => FIRST_THREADS,
  });

  // Read apart from the story, so a new score alone does not fetch the comments again.
  private readonly storyId = computed(() => this.story().id);
  private readonly count = computed(() => this.story().comments);

  protected readonly comments = rxResource({
    params: () => ({ id: this.storyId(), threads: this.threads(), count: this.count() }),
    stream: ({ params }) => this.api.getComments(params.id, params.threads),
  });

  // What was last read for this story stays on screen while more, or newer, is fetched.
  protected readonly page = linkedSignal<CommentPage | undefined, CommentPage | undefined>({
    source: () => (this.comments.hasValue() ? this.comments.value() : undefined),
    computation: (latest, previous) =>
      latest ?? (previous?.value?.storyId === this.story().id ? previous.value : undefined),
  });

  protected readonly discussionUrl = computed(
    () => `https://news.ycombinator.com/item?id=${this.story().id}`,
  );
  protected readonly canShowMore = computed(() => {
    const page = this.page();
    return !!page && this.threads() < Math.min(page.threads, MOST_THREADS);
  });

  constructor() {
    effect(() => {
      const dialog = this.dialog()?.nativeElement;
      if (dialog && !dialog.open) {
        dialog.showModal();
      }
    });
  }

  protected showMore() {
    this.threads.update((threads) => Math.min(threads + MORE_THREADS, MOST_THREADS));
  }

  /** A click on the dimmed page around the sheet lands on the dialog itself. */
  protected closeFromBackdrop(event: MouseEvent, dialog: HTMLDialogElement) {
    if (event.target === dialog) {
      dialog.close();
    }
  }
}
