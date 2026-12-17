import { TestBed } from '@angular/core/testing';
import { gsap } from 'gsap';
import { StoryMotion } from './story-motion';

describe('StoryMotion', () => {
  function preferring(reduced: boolean) {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: reduced && query.includes('reduce'),
    }));
    return TestBed.inject(StoryMotion);
  }

  function story() {
    const element = document.createElement('li');
    document.body.append(element);
    return element;
  }

  const finish = () => gsap.globalTimeline.getChildren().forEach((tween) => tween.progress(1));

  afterEach(() => {
    finish();
    vi.unstubAllGlobals();
    document.body.replaceChildren();
  });

  it('starts an arriving story unseen, then removes everything it set', async () => {
    const motion = preferring(false);
    const element = story();
    // A story usually arrives between two animation frames, where GSAP delays its writes.
    gsap.ticker.frame += 1;

    motion.enter(element);
    await Promise.resolve();

    expect(element.style.opacity).toBe('0');
    finish();
    expect(element.getAttribute('style') ?? '').toBe('');
  });

  it('moves stories that arrive together as one group', async () => {
    const motion = preferring(false);
    const from = vi.spyOn(gsap, 'from');
    const [a, b] = [story(), story()];

    motion.enter(a);
    motion.enter(b);
    await Promise.resolve();

    expect(from).toHaveBeenCalledOnce();
    expect(from.mock.calls[0][0]).toEqual([a, b]);
  });

  it('makes the change at once when rearranging', () => {
    const motion = preferring(false);
    const change = vi.fn();

    motion.rearrange([story()], change);

    expect(change).toHaveBeenCalledOnce();
  });

  it.each([
    ['enter', (motion: StoryMotion, element: Element) => motion.enter(element)],
    ['appear', (motion: StoryMotion, element: Element) => motion.appear(element)],
  ])('%s leaves the element alone for a reader who asked for less motion', async (_, move) => {
    const motion = preferring(true);
    const element = story();

    move(motion, element);
    await Promise.resolve();

    expect(element.hasAttribute('style')).toBe(false);
  });

  it('still makes the change, without movement, for a reader who asked for less motion', () => {
    const motion = preferring(true);
    const element = story();
    const change = vi.fn();

    motion.rearrange([element], change);
    TestBed.tick();

    expect(change).toHaveBeenCalledOnce();
    expect(element.hasAttribute('style')).toBe(false);
  });

  it('leaves the element alone where the preference cannot be asked', async () => {
    vi.stubGlobal('matchMedia', undefined);
    const element = story();

    TestBed.inject(StoryMotion).enter(element);
    await Promise.resolve();

    expect(element.hasAttribute('style')).toBe(false);
  });
});
