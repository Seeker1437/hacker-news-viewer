import { readFileSync } from 'node:fs';
import { TestBed } from '@angular/core/testing';
import axe from 'axe-core';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { App } from './app';
import { StoriesApi } from './stories/data/stories-api';
import { StoryEvents } from './stories/data/story-events';
import { Story, StoryPage } from './stories/data/story';

const story: Story = {
  id: 101,
  title: 'An article',
  url: 'https://www.example.com/post',
  by: 'alice',
  time: '2026-12-11T10:00:00+00:00',
  score: 12,
  comments: 3,
  summary: null,
};
const page: StoryPage = {
  items: [story, { ...story, id: 202, title: 'Ask HN: no link', url: null, by: null }],
  page: 2,
  pageSize: 20,
  totalCount: 60,
  totalPages: 3,
  anchor: 202,
  newerCount: 3,
};

async function violationsFor(response: Observable<StoryPage>) {
  TestBed.configureTestingModule({
    providers: [
      { provide: StoriesApi, useValue: { getStories: () => response } },
      { provide: StoryEvents, useValue: { events: NEVER } },
    ],
  });
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();
  // jsdom does no layout, so axe cannot judge contrast here. The theme test below does.
  const results = await axe.run(fixture.nativeElement, {
    rules: { 'color-contrast': { enabled: false } },
  });
  fixture.destroy();
  return results.violations.map((violation) => violation.id);
}

describe('accessibility', () => {
  it('has no axe violations with a list, a pager and new stories on offer', async () => {
    expect(await violationsFor(of(page))).toEqual([]);
  });

  it('has no axe violations when nothing matches', async () => {
    const empty = { ...page, items: [], page: 1, totalCount: 0, totalPages: 0, newerCount: 0 };
    expect(await violationsFor(of(empty))).toEqual([]);
  });

  it('has no axe violations when the stories cannot be loaded', async () => {
    expect(await violationsFor(throwError(() => new Error('503')))).toEqual([]);
  });
});

describe('theme contrast (WCAG AA)', () => {
  const css = readFileSync('src/styles.css', 'utf8');
  type Scheme = 'light' | 'dark';
  type Rgb = readonly [number, number, number];

  /** A colour token as written: six hex digits, or eight when it is see-through. */
  function token(name: string, scheme: Scheme): string {
    const value = new RegExp(`--${name}:\\s*([^;]+);`).exec(css)![1];
    const pair = /light-dark\((#\w{6,8}),\s*(#\w{6,8})\)/.exec(value);
    return pair ? pair[scheme === 'light' ? 1 : 2] : value.trim();
  }

  const rgb = (hex: string): Rgb =>
    [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16)) as unknown as Rgb;

  /** What a see-through colour looks like over a solid one. */
  function over(glass: string, behind: string): Rgb {
    const alpha = parseInt(glass.slice(7, 9), 16) / 255;
    const back = rgb(behind);
    return rgb(glass).map((c, i) => c * alpha + back[i] * (1 - alpha)) as unknown as Rgb;
  }

  function luminance(colour: Rgb): number {
    const [r, g, b] = colour
      .map((c) => c / 255)
      .map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
  }

  function contrast(a: Rgb, b: Rgb): number {
    const [lighter, darker] = [luminance(a), luminance(b)].sort((x, y) => y - x);
    return (lighter + 0.05) / (darker + 0.05);
  }

  const FIELD = ['bg', 'field-1', 'field-2', 'field-3', 'field-4'] as const;

  // Everything text can end up on. Blur only averages what is behind the glass, so the
  // extremes below are the worst cases.
  const surfaces: Record<string, (scheme: Scheme) => Rgb[]> = {
    // Cards and panels: clear glass, over the colour field only.
    'a card': (scheme) => FIELD.map((name) => over(token('glass', scheme), token(name, scheme))),
    // The bars and the rank chip: dense glass, over the field, cards or any picture at all.
    'a bar': (scheme) =>
      [...FIELD.map((name) => token(name, scheme)), '#000000', '#ffffff'].map((behind) =>
        over(token('glass-strong', scheme), behind),
      ),
    // Glass when the browser cannot blur or the reader asks for less transparency.
    'the solid fallback': (scheme) => [rgb(token('surface', scheme))],
  };

  const inks = [
    { ink: 'text', minimum: 4.5 },
    { ink: 'muted', minimum: 4.5 },
    { ink: 'accent-text', minimum: 4.5 },
    { ink: 'control-border', minimum: 3 },
  ];

  const cases = (['light', 'dark'] as const).flatMap((scheme) =>
    Object.keys(surfaces).flatMap((surface) => inks.map((ink) => ({ scheme, surface, ...ink }))),
  );

  it.each(cases)(
    '$ink on $surface reaches $minimum:1 in the $scheme scheme',
    ({ scheme, surface, ink, minimum }) => {
      const foreground = rgb(token(ink, scheme));
      const worst = Math.min(...surfaces[surface](scheme).map((b) => contrast(foreground, b)));
      expect(worst).toBeGreaterThanOrEqual(minimum);
    },
  );

  /** A solid colour laid over another at the given strength, as color-mix with transparent does. */
  const mix = (top: Rgb, strength: number, behind: Rgb): Rgb =>
    top.map((c, i) => c * strength + behind[i] * (1 - strength)) as unknown as Rgb;

  // The capsules in a story's foot are tinted fills on a card, so they are checked on every card
  // surface. The strengths are the ones in story-item.css.
  it.each(['light', 'dark'] as const)(
    'a source capsule keeps its label readable in every tint in the %s scheme',
    (scheme) => {
      const text = rgb(token('text', scheme));
      const cards = [...surfaces['a card'](scheme), ...surfaces['the solid fallback'](scheme)];
      const worst = Math.min(
        ...['field-1', 'field-2', 'field-3', 'field-4'].flatMap((tint) =>
          cards.map((card) => contrast(text, mix(rgb(token(tint, scheme)), 0.55, card))),
        ),
      );
      expect(worst).toBeGreaterThanOrEqual(4.5);
    },
  );

  it.each(['light', 'dark'] as const)(
    'the counts capsule keeps its figures readable in the %s scheme',
    (scheme) => {
      const text = rgb(token('text', scheme));
      const cards = [...surfaces['a card'](scheme), ...surfaces['the solid fallback'](scheme)];
      const worst = Math.min(...cards.map((card) => contrast(text, mix(text, 0.07, card))));
      expect(worst).toBeGreaterThanOrEqual(4.5);
    },
  );

  it.each(['light', 'dark'] as const)(
    'the page title reads straight on the colour field in the %s scheme',
    (scheme) => {
      const text = rgb(token('text', scheme));
      const worst = Math.min(...FIELD.map((name) => contrast(text, rgb(token(name, scheme)))));
      expect(worst).toBeGreaterThanOrEqual(4.5);
    },
  );

  it.each(['light', 'dark'] as const)(
    'the filled button label reads on its fill in the %s scheme',
    (scheme) => {
      const ratio = contrast(rgb(token('on-accent', scheme)), rgb(token('accent-text', scheme)));
      expect(ratio).toBeGreaterThanOrEqual(4.5);
    },
  );

  it('measures black on white as 21:1, and half-clear white over black as mid grey', () => {
    expect(contrast([0, 0, 0], [255, 255, 255])).toBeCloseTo(21);
    expect(over('#ffffff80', '#000000').map(Math.round)).toEqual([128, 128, 128]);
  });
});
