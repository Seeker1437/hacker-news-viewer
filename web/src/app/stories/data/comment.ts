/** One comment and the replies shown under it. The text is plain, never HTML. */
export interface StoryComment {
  readonly id: number;
  /** Null when the comment was removed and is only kept for its replies. */
  readonly by: string | null;
  readonly time: string;
  /** Its paragraphs. */
  readonly text: readonly string[];
  /** The text was cut short. The whole of it is on Hacker News. */
  readonly truncated: boolean;
  readonly replies: readonly StoryComment[];
  /** Direct replies that exist on Hacker News and are not in `replies`. */
  readonly moreReplies: number;
}

export interface CommentPage {
  readonly storyId: number;
  /** Every comment on the story, at any depth. */
  readonly total: number;
  /** How many comments reply to the story itself. */
  readonly threads: number;
  readonly items: readonly StoryComment[];
}
