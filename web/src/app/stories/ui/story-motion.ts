import { Injector, Service, afterNextRender, inject } from '@angular/core';
import { gsap } from 'gsap';

const EASE = 'power3.out';

/**
 * Every movement on the page that CSS cannot do alone. Each one ends by removing what it set,
 * so the stylesheet stays the only lasting source of how things look.
 *
 * Only opacity and transform are animated, so no frame needs a new layout.
 * Nothing moves for a reader who asked for less motion, or where that cannot be asked.
 */
@Service()
export class StoryMotion {
  private readonly injector = inject(Injector);
  private arriving: Element[] = [];

  /** A story that has just been added to the page. Those added together rise in one after another. */
  enter(story: Element) {
    if (!allowed() || this.arriving.push(story) > 1) {
      return;
    }
    queueMicrotask(() => {
      const stories = this.arriving;
      this.arriving = [];
      rise(stories);
    });
  }

  /** Something small that has just appeared, such as the offer of new stories. */
  appear(element: Element) {
    if (allowed()) {
      gsap.from(element, {
        opacity: 0,
        scale: 0.94,
        duration: 0.3,
        ease: EASE,
        clearProps: 'all',
        lazy: false,
      });
    }
  }

  /** Makes a change that puts the given stories in new places, then brings them in where they now are. */
  rearrange(stories: Element[], change: () => void) {
    change();
    if (allowed()) {
      // After Angular has drawn the change and before the browser paints it, so the new
      // arrangement is never seen standing still first.
      afterNextRender(() => rise(stories), { injector: this.injector });
    }
  }
}

function rise(stories: Element[]) {
  // One that is still on its way in is finished first, so it starts again from rest.
  gsap.getTweensOf(stories).forEach((tween) => tween.progress(1));
  const seen = stories.filter(nearScreen);
  gsap.from(seen, {
    opacity: 0,
    y: 14,
    duration: 0.45,
    ease: EASE,
    // The whole group takes about the same time however many there are.
    stagger: { amount: Math.min(0.25, seen.length * 0.03) },
    // GSAP would otherwise put the first write off until its next frame.
    lazy: false,
    clearProps: 'all',
  });
}

function allowed(): boolean {
  return (
    typeof matchMedia === 'function' && !matchMedia('(prefers-reduced-motion: reduce)').matches
  );
}

/** Whether any of it is on screen or within a screen of it. Moving what cannot be seen is wasted work. */
function nearScreen(element: Element): boolean {
  const { top, bottom } = element.getBoundingClientRect();
  return bottom > -innerHeight && top < 2 * innerHeight;
}
