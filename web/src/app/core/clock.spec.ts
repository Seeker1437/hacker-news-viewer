import { TestBed } from '@angular/core/testing';
import { Clock } from './clock';

describe('Clock', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-12-11T12:00:00Z'));
  });

  afterEach(() => vi.useRealTimers());

  it('starts at the current time and moves on every 30 seconds', () => {
    const clock = TestBed.inject(Clock);
    const start = Date.parse('2026-12-11T12:00:00Z');
    expect(clock.now()).toBe(start);

    vi.advanceTimersByTime(29_999);
    expect(clock.now()).toBe(start);

    vi.advanceTimersByTime(1);
    expect(clock.now()).toBe(start + 30_000);
  });
});
