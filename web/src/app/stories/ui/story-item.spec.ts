import { TestBed } from '@angular/core/testing';
import { Story } from '../data/story';
import { StoryItem } from './story-item';

describe('StoryItem', () => {
  const story: Story = {
    id: 7,
    title: 'A title',
    url: 'https://www.example.com/post',
    by: 'alice',
    time: '2026-12-11T10:00:00+00:00',
    score: 12,
    comments: 3,
    summary: null,
  };

  function render(overrides: Partial<Story>) {
    const fixture = TestBed.createComponent(StoryItem);
    fixture.componentRef.setInput('story', { ...story, ...overrides });
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  const host = (el: HTMLElement) => el.querySelector('.host')?.textContent;

  it.each([
    ['https://www.example.com/post', 'example.com'],
    ['https://blog.example.com/post', 'blog.example.com'],
    ['https://awww.example.com/', 'awww.example.com'],
    ['http://example.com:8080/a?b=c', 'example.com'],
  ])('shows the site of %s as %s', (url, expected) => {
    expect(host(render({ url }))).toBe(expected);
  });

  it.each([null, 'not a url'])('tags a story whose url is %s as a discussion', (url) => {
    const el = render({ url });

    expect(host(el)).toBe('news.ycombinator.com');
    expect(el.querySelector('.heading')!.firstElementChild!.textContent).toBe('discussion');
  });

  it('has no tag on a story with a link', () => {
    expect(render({}).querySelector('.tag')).toBeNull();
  });

  const text = (el: Element) => el.textContent.replace(/\s+/g, ' ').trim();

  it('names the author, or says there is none without leaving the slot empty', () => {
    expect(text(render({}).querySelector('.author')!)).toBe('by alice');
    expect(text(render({ by: null }).querySelector('.author')!)).toBe('—author unknown');
    expect(render({ by: null }).querySelector('.author [aria-hidden]')!.textContent).toBe('—');
  });

  it.each<[Partial<Story>, string]>([
    [{}, 'a story with everything'],
    [{ url: null }, 'a story with no link'],
    [{ by: null }, 'a story with no author'],
    [{ summary: 'Some words.' }, 'a story with a summary'],
  ])('keeps the same five parts in the same order for %o (%s)', (overrides) => {
    const parts = Array.from(render(overrides).querySelector('.foot')!.children);

    expect(parts.map((part) => part.className || part.localName)).toEqual([
      'host',
      'author',
      'time',
      'stats',
    ]);
    expect(Array.from(parts[3].children).map((part) => part.className)).toEqual([
      'stat',
      'stat comments',
    ]);
  });

  it('gives the exact time to a reader who hovers over the age', () => {
    const time = render({}).querySelector('time')!;

    expect(time.title).toBe(new Date(story.time).toLocaleString());
    expect(time.getAttribute('datetime')).toBe(story.time);
  });

  describe('summary', () => {
    it('shows the summary as text under the title', () => {
      const el = render({ summary: 'I built a thing.' });

      expect(el.querySelector('.summary')!.textContent).toBe('I built a thing.');
      expect(el.querySelector('.heading')!.nextElementSibling!.className).toBe('summary');
    });

    it('has no summary element when there is none', () => {
      expect(render({ summary: null }).querySelector('.summary')).toBeNull();
    });

    it('never treats a summary as markup', () => {
      const el = render({ summary: '<img src=x onerror=alert(1)><b>bold</b>' });
      const summary = el.querySelector('.summary')!;

      expect(summary.children).toHaveLength(0);
      expect(summary.textContent).toBe('<img src=x onerror=alert(1)><b>bold</b>');
    });
  });

  describe('counts', () => {
    const stat = (el: HTMLElement) =>
      el.querySelector('.stat:not(.comments)')!.textContent.replace(/\s+/g, ' ').trim();
    const comments = (el: HTMLElement) => el.querySelector<HTMLAnchorElement>('.comments')!;

    it.each([
      [0, '0 points'],
      [1, '1 point'],
      [128, '128 points'],
    ])('reads a score of %i as "%s"', (score, expected) => {
      expect(stat(render({ score }))).toBe(expected);
    });

    it.each([
      [0, '0 comments'],
      [1, '1 comment'],
      [37, '37 comments'],
    ])('reads %i comments as "%s"', (count, expected) => {
      expect(
        comments(render({ comments: count }))
          .textContent.replace(/\s+/g, ' ')
          .trim(),
      ).toBe(expected);
    });

    it('links the comment count to the discussion, in a new tab', () => {
      const link = comments(render({ id: 42 }));

      expect(link.href).toBe('https://news.ycombinator.com/item?id=42');
      expect([link.target, link.rel]).toEqual(['_blank', 'noopener noreferrer']);
    });
  });

  describe('opening the comments', () => {
    function clicked(init: MouseEventInit) {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.detectChanges();
      let asked = 0;
      fixture.componentInstance.discuss.subscribe(() => asked++);
      const event = new MouseEvent('click', { bubbles: true, cancelable: true, ...init });
      fixture.nativeElement.querySelector('.comments').dispatchEvent(event);
      return { asked, followed: !event.defaultPrevented };
    }

    it('asks for the comments here on a plain click, and does not leave the page', () => {
      expect(clicked({})).toEqual({ asked: 1, followed: false });
    });

    it.each([{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { button: 1 }])(
      'leaves a click with %o to the browser, which opens Hacker News',
      (init) => {
        expect(clicked(init)).toEqual({ asked: 0, followed: true });
      },
    );

    it('says whether its comments are open', () => {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.detectChanges();
      const link: HTMLElement = fixture.nativeElement.querySelector('.comments');
      expect(link.getAttribute('aria-expanded')).toBe('false');

      fixture.componentRef.setInput('discussing', true);
      fixture.detectChanges();

      expect(link.getAttribute('aria-expanded')).toBe('true');
    });
  });

  describe('without a picture', () => {
    function failed(overrides: Partial<Story>) {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', { ...story, ...overrides });
      fixture.detectChanges();
      fixture.nativeElement.querySelector('img')?.dispatchEvent(new Event('error'));
      fixture.detectChanges();
      return fixture.nativeElement.querySelector('.thumbnail') as HTMLElement;
    }

    it("shows the site's initial, hidden from screen readers", () => {
      const monogram = failed({ url: 'https://www.example.com/post' }).querySelector('.monogram')!;

      expect(monogram.textContent.trim()).toBe('E');
      expect(monogram.querySelector('svg')).toBeNull();
      expect(monogram.getAttribute('aria-hidden')).toBe('true');
    });

    it('shows a speech mark, not a letter, for a discussion, on the first colour', () => {
      const frame = failed({ url: null });

      expect(frame.querySelector('.monogram')!.textContent.trim()).toBe('');
      expect(frame.querySelector('.monogram svg')).not.toBeNull();
      expect(frame.dataset['tint']).toBe('1');
    });

    it('gives a site the same one of four colours every time', () => {
      const tints = [
        'a.example',
        'b.example',
        'c.example',
        'd.example',
        'e.example',
        'f.example',
      ].map((site) => failed({ url: `https://${site}/` }).dataset['tint']);

      expect(failed({ url: 'https://a.example/other' }).dataset['tint']).toBe(tints[0]);
      expect(tints.every((tint) => ['1', '2', '3', '4'].includes(tint!))).toBe(true);
      expect(new Set(tints).size).toBeGreaterThan(1);
    });

    it('gives the source capsule the colour of its tile, picture or not', () => {
      const el = failed({ url: 'https://a.example/' });
      const capsule = el.parentElement!.querySelector<HTMLElement>('.host')!;

      expect(capsule.dataset['tint']).toBe(el.dataset['tint']);
      expect(render({}).querySelector<HTMLElement>('.host')!.dataset['tint']).toMatch(/^[1-4]$/);
    });

    it('has no colour of its own while a picture is showing', () => {
      const el = render({});

      expect(el.querySelector<HTMLElement>('.thumbnail')!.dataset['tint']).toBeUndefined();
      expect(el.querySelector('.monogram')).toBeNull();
    });
  });

  describe('thumbnail', () => {
    const image = (el: HTMLElement) => el.querySelector<HTMLImageElement>('.thumbnail img');

    it('asks the API for the picture of a story with a link', () => {
      const img = image(render({ id: 42 }))!;

      expect(img.getAttribute('src')).toBe('/api/stories/42/image');
      expect([img.getAttribute('width'), img.getAttribute('height')]).toEqual(['320', '180']);
    });

    it('does not ask again for a picture that failed when only the counts change', () => {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.detectChanges();
      image(fixture.nativeElement)!.dispatchEvent(new Event('error'));

      fixture.componentRef.setInput('story', { ...story, score: story.score + 1 });
      fixture.detectChanges();

      expect(image(fixture.nativeElement)).toBeNull();
      expect(fixture.nativeElement.querySelector('.stat').textContent).toContain(story.score + 1);
    });

    it('asks for the picture of a different story that takes its place', () => {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.detectChanges();
      image(fixture.nativeElement)!.dispatchEvent(new Event('error'));

      fixture.componentRef.setInput('story', { ...story, id: 77 });
      fixture.detectChanges();

      expect(image(fixture.nativeElement)!.getAttribute('src')).toBe('/api/stories/77/image');
    });

    it('is decorative, so a screen reader hears the title once', () => {
      expect(image(render({}))!.getAttribute('alt')).toBe('');
    });

    it('keeps an empty frame for a story without a link', () => {
      const el = render({ url: null });

      expect(image(el)).toBeNull();
      expect(el.querySelector('.thumbnail')).not.toBeNull();
    });

    it('loads lazily unless the story is one of the first on screen', () => {
      expect(image(render({}))!.getAttribute('loading')).toBe('lazy');

      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.componentRef.setInput('priority', true);
      fixture.detectChanges();
      const first = image(fixture.nativeElement)!;

      expect(first.getAttribute('loading')).toBe('eager');
      expect(first.getAttribute('fetchpriority')).toBe('high');
    });

    it('leaves the frame empty when the article has no picture', () => {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.detectChanges();

      image(fixture.nativeElement)!.dispatchEvent(new Event('error'));
      fixture.detectChanges();

      expect(image(fixture.nativeElement)).toBeNull();
      expect(fixture.nativeElement.querySelector('.thumbnail')).not.toBeNull();
    });

    it('tries again when the row is given a different story', () => {
      const fixture = TestBed.createComponent(StoryItem);
      fixture.componentRef.setInput('story', story);
      fixture.detectChanges();
      image(fixture.nativeElement)!.dispatchEvent(new Event('error'));
      fixture.detectChanges();

      fixture.componentRef.setInput('story', { ...story, id: 8 });
      fixture.detectChanges();

      expect(image(fixture.nativeElement)!.getAttribute('src')).toBe('/api/stories/8/image');
    });
  });
});
