import { TestBed } from '@angular/core/testing';
import { LayoutPreference } from './layout-preference';

const KEY = 'hacker-news-viewer.layout';

describe('LayoutPreference', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => vi.restoreAllMocks());

  const preference = () => TestBed.inject(LayoutPreference);

  it('starts as a list for a first-time reader', () => {
    expect(preference().layout()).toBe('list');
  });

  it('starts as cards for a reader who chose cards before', () => {
    localStorage.setItem(KEY, 'cards');

    expect(preference().layout()).toBe('cards');
  });

  it('falls back to a list when the stored value is not a layout', () => {
    localStorage.setItem(KEY, 'grid');

    expect(preference().layout()).toBe('list');
  });

  it.each(['cards', 'list'] as const)('remembers a choice of %s', (layout) => {
    localStorage.setItem(KEY, layout === 'cards' ? 'list' : 'cards');

    preference().choose(layout);

    expect(preference().layout()).toBe(layout);
    expect(localStorage.getItem(KEY)).toBe(layout);
  });

  it('starts as a list when storage cannot be read', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('denied', 'SecurityError');
    });

    expect(preference().layout()).toBe('list');
  });

  it('keeps a choice for this visit when storage cannot be written', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('full', 'QuotaExceededError');
    });

    preference().choose('cards');

    expect(preference().layout()).toBe('cards');
  });
});
