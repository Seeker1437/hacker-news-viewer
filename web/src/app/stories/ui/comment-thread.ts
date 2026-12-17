import { Component, computed, inject, input } from '@angular/core';
import { Clock } from '../../core/clock';
import { timeAgo } from '../../core/time-ago';
import { StoryComment } from '../data/comment';

/** A comment with its replies under it, each drawn by this same component. */
@Component({
  selector: 'app-comment-thread',
  templateUrl: './comment-thread.html',
  styleUrl: './comment-thread.css',
})
export class CommentThread {
  private readonly clock = inject(Clock);

  readonly comment = input.required<StoryComment>();

  protected readonly url = computed(
    () => `https://news.ycombinator.com/item?id=${this.comment().id}`,
  );
  protected readonly age = computed(() => timeAgo(this.comment().time, this.clock.now()));
  protected readonly posted = computed(() => new Date(this.comment().time).toLocaleString());
}
