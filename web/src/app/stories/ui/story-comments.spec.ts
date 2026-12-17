import { TestBed } from '@angular/core/testing';
import { Observable, Subject, of, throwError } from 'rxjs';
import { CommentPage, StoryComment } from '../data/comment';
import { StoriesApi } from '../data/stories-api';
import { Story } from '../data/story';
import { StoryComments } from './story-comments';

describe('StoryComments', () => {
  const story: Story = {
    id: 7,
    title: 'A title',
    url: null,
    by: 'alice',
    time: '2026-12-11T10:00:00+00:00',
    score: 12,
    comments: 3,
    summary: null,
  };

  const comment = (id: number, more: Partial<StoryComment> = {}): StoryComment => ({
    id,
    by: `reader${id}`,
    time: '2026-12-11T11:00:00+00:00',
    text: [`Comment ${id}`],
    truncated: false,
    replies: [],
    moreReplies: 0,
    ...more,
  });

  const pageOf = (items: StoryComment[], threads = items.length, storyId = 7): CommentPage => ({
    storyId,
    total: 40,
    threads,
    items,
  });

  let asked: [number, number][];
  let answer: (storyId: number, threads: number) => Observable<CommentPage>;

  beforeEach(() => {
    asked = [];
    // jsdom has the element but not its modal behaviour.
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.setAttribute('open', '');
    };
    answer = () => of(pageOf([comment(1)]));
    TestBed.configureTestingModule({
      providers: [
        {
          provide: StoriesApi,
          useValue: {
            getComments: (storyId: number, threads: number) => {
              asked.push([storyId, threads]);
              return answer(storyId, threads);
            },
          },
        },
      ],
    });
  });

  async function render(inputs: Record<string, unknown> = {}) {
    const fixture = TestBed.createComponent(StoryComments);
    fixture.componentRef.setInput('story', story);
    for (const [name, value] of Object.entries(inputs)) {
      fixture.componentRef.setInput(name, value);
    }
    await fixture.whenStable();
    return fixture;
  }

  const text = (el: Element | null) => el?.textContent.replace(/\s+/g, ' ').trim();

  it('asks for the first five threads of its story', async () => {
    await render();

    expect(asked).toEqual([[7, 5]]);
  });

  it('nests replies under the comment they answer', async () => {
    answer = () => of(pageOf([comment(1, { replies: [comment(2, { replies: [comment(3)] })] })]));

    const el: HTMLElement = (await render()).nativeElement;

    const nested = el.querySelector('.threads > li .replies > li .replies > li');
    expect(text(nested!.querySelector('.text'))).toBe('Comment 3');
    expect(el.querySelectorAll('.threads > li')).toHaveLength(1);
  });

  it('links to Hacker News for replies it does not show and for text that was cut', async () => {
    answer = () => of(pageOf([comment(1, { moreReplies: 4, truncated: true })]));

    const el: HTMLElement = (await render()).nativeElement;

    const links = [...el.querySelectorAll<HTMLAnchorElement>('app-comment-thread a.more')];
    expect(links.map((link) => [text(link), link.href])).toEqual([
      ['Read the rest on Hacker News', 'https://news.ycombinator.com/item?id=1'],
      ['4 more replies on Hacker News', 'https://news.ycombinator.com/item?id=1'],
    ]);
  });

  it('shows markup in a comment as text', async () => {
    answer = () => of(pageOf([comment(1, { text: ['<img src=x onerror=alert(1)>'] })]));

    const el: HTMLElement = (await render()).nativeElement;

    expect(el.querySelector('.text img')).toBeNull();
    expect(text(el.querySelector('.text'))).toBe('<img src=x onerror=alert(1)>');
  });

  it('marks a removed comment that is kept for its replies', async () => {
    answer = () => of(pageOf([comment(1, { by: null, text: [], replies: [comment(2)] })]));

    const el: HTMLElement = (await render()).nativeElement;

    expect(text(el.querySelector('.byline .gone'))).toBe('removed');
  });

  it('always links to the whole discussion, with the total', async () => {
    const el: HTMLElement = (await render()).nativeElement;

    const link = el.querySelector<HTMLAnchorElement>('footer a')!;
    expect(text(link)).toBe('All 40 comments on Hacker News');
    expect(link.href).toBe('https://news.ycombinator.com/item?id=7');
  });

  it('offers more threads while there are more, ten at a time, and keeps what is shown meanwhile', async () => {
    const later = new Subject<CommentPage>();
    answer = (_, threads) => (threads === 5 ? of(pageOf([comment(1)], 12)) : later);
    const fixture = await render();
    const el: HTMLElement = fixture.nativeElement;

    el.querySelector<HTMLButtonElement>('footer button')!.click();
    fixture.detectChanges();

    expect(asked.at(-1)).toEqual([7, 15]);
    expect(el.querySelectorAll('.threads > li')).toHaveLength(1);

    later.next(pageOf([comment(1), comment(2)], 12));
    later.complete();
    await fixture.whenStable();

    expect(el.querySelectorAll('.threads > li')).toHaveLength(2);
    expect(el.querySelector('footer button')).toBeNull();
  });

  it('offers no more when every thread is shown', async () => {
    answer = () => of(pageOf([comment(1), comment(2)], 2));

    expect((await render()).nativeElement.querySelector('footer button')).toBeNull();
  });

  it('reads the comments again when the story gets a new comment count', async () => {
    const fixture = await render();

    fixture.componentRef.setInput('story', { ...story, comments: 4 });
    await fixture.whenStable();

    expect(asked).toEqual([
      [7, 5],
      [7, 5],
    ]);
  });

  it('does not read again for a new score alone', async () => {
    const fixture = await render();

    fixture.componentRef.setInput('story', { ...story, score: 99 });
    await fixture.whenStable();

    expect(asked).toHaveLength(1);
  });

  it('says so when nobody has commented', async () => {
    answer = () => of(pageOf([], 0));

    expect(text((await render()).nativeElement.querySelector('.note'))).toBe(
      'Nobody has commented yet.',
    );
  });

  it('offers a retry when the comments cannot be loaded', async () => {
    answer = () => throwError(() => new Error('down'));
    const fixture = await render();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('[role=alert]')).not.toBeNull();

    answer = () => of(pageOf([comment(1)]));
    el.querySelector<HTMLButtonElement>('.note button')!.click();
    await fixture.whenStable();

    expect(el.querySelectorAll('.threads > li')).toHaveLength(1);
  });

  it('says it is closed when the close button is used', async () => {
    const fixture = await render();
    let closed = 0;
    fixture.componentInstance.closed.subscribe(() => closed++);

    fixture.nativeElement.querySelector('.close').click();

    expect(closed).toBe(1);
  });

  it('opens as a modal sheet named after the story when asked to', async () => {
    const fixture = await render({ sheet: true });
    const dialog: HTMLDialogElement = fixture.nativeElement.querySelector('dialog');

    expect(dialog.open).toBe(true);
    expect(dialog.getAttribute('aria-label')).toBe('Comments on A title');
    expect(text(dialog.querySelector('.story'))).toBe('A title');
    expect(fixture.nativeElement.querySelector('section')).toBeNull();
  });
});
