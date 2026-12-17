import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { ListViewStore } from './list-view-store';

describe('ListViewStore', () => {
  let location: Location;
  let pushed: ReturnType<typeof vi.spyOn>;
  let replaced: ReturnType<typeof vi.spyOn>;

  function create() {
    const store = TestBed.inject(ListViewStore);
    TestBed.tick();
    return store;
  }

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [ListViewStore] });
    location = TestBed.inject(Location);
    pushed = vi.spyOn(location, 'go');
    replaced = vi.spyOn(location, 'replaceState');
  });

  it('starts on page 1 with no term and leaves a plain URL alone', () => {
    const store = create();

    expect([store.term(), store.page()]).toEqual(['', 1]);
    expect(pushed).not.toHaveBeenCalled();
    expect(replaced).not.toHaveBeenCalled();
  });

  it('reopens the search and page named in the URL', () => {
    location.replaceState('/', 'q=rust&page=2');
    replaced.mockClear();

    const store = create();

    expect([store.term(), store.page()]).toEqual(['rust', 2]);
    expect(replaced).not.toHaveBeenCalled();
  });

  it('ignores unusable and unknown URL arguments and cleans the URL in place', () => {
    location.replaceState('/', 'page=abc&pageSize=500&utm_source=mail');
    replaced.mockClear();

    const store = create();

    expect([store.term(), store.page()]).toEqual(['', 1]);
    expect(location.path()).toBe('');
    expect(replaced).toHaveBeenCalledExactlyOnceWith('/', '');
    expect(pushed).not.toHaveBeenCalled();
  });

  it('keeps the path when it rewrites the query', () => {
    location.replaceState('/newest', 'page=2');
    const store = create();

    store.goToPage(3);
    TestBed.tick();
    expect(pushed).toHaveBeenCalledExactlyOnceWith('/newest', 'page=3');

    store.search('rust');
    TestBed.tick();
    expect(replaced).toHaveBeenLastCalledWith('/newest', 'q=rust');
  });

  it('adds a history entry per chosen page so Back returns to the previous one', () => {
    const store = create();

    store.goToPage(2);
    TestBed.tick();
    expect(location.path()).toBe('?page=2');
    expect(pushed).toHaveBeenCalledOnce();
    expect(replaced).not.toHaveBeenCalled();

    location.back();
    expect(store.page()).toBe(1);

    location.forward();
    expect(store.page()).toBe(2);
  });

  it('opens the list named in the URL', () => {
    location.replaceState('/', 'feed=top');

    expect(create().feed()).toBe('top');
  });

  it('changes list from page 1, keeps the search, and lets Back return', () => {
    location.replaceState('/', 'q=rust&page=3');
    const store = create();
    pushed.mockClear();

    store.chooseFeed('top');
    TestBed.tick();

    expect([store.feed(), store.term(), store.page()]).toEqual(['top', 'rust', 1]);
    expect(location.path()).toBe('?feed=top&q=rust');
    expect(pushed).toHaveBeenCalledOnce();

    location.back();
    expect([store.feed(), store.page()]).toEqual(['newest', 3]);
  });

  it('does nothing when the list already shown is chosen again', () => {
    const store = create();

    store.chooseFeed('newest');
    TestBed.tick();

    expect(pushed).not.toHaveBeenCalled();
    expect(store.feed()).toBe('newest');
  });

  it('keeps the list when a search is applied', () => {
    location.replaceState('/', 'feed=top');
    const store = create();

    store.search('go');
    TestBed.tick();

    expect(location.path()).toBe('?feed=top&q=go');
  });

  it('follows Back to an earlier search', () => {
    const store = create();
    store.search('rust');
    TestBed.tick();
    store.goToPage(2);
    TestBed.tick();
    store.search('go');
    TestBed.tick();
    location.go('/', 'q=zig');

    expect(store.term()).toBe('zig');
    location.back();
    expect([store.term(), store.page()]).toEqual(['go', 1]);
    location.back();
    expect([store.term(), store.page()]).toEqual(['rust', 1]);
  });

  it('applies a search from page 1 and rewrites the current history entry', () => {
    const store = create();
    store.goToPage(3);
    TestBed.tick();

    store.search('rust');
    TestBed.tick();

    expect([store.term(), store.page()]).toEqual(['rust', 1]);
    expect(location.path()).toBe('?q=rust');
    expect(pushed).toHaveBeenCalledOnce();
    expect(replaced).toHaveBeenCalledOnce();
  });

  it('trims the term before it reaches the URL', () => {
    const store = create();

    store.search('  rust ');
    TestBed.tick();

    expect(store.term()).toBe('rust');
    expect(replaced).toHaveBeenCalledExactlyOnceWith('/', 'q=rust');
  });

  it('stays on the page when the same term is applied again', () => {
    location.replaceState('/', 'q=rust&page=2');
    const store = create();

    store.search(' rust ');
    TestBed.tick();

    expect(store.page()).toBe(2);
  });

  it('corrects a page without leaving the wrong one in history', () => {
    const store = create();
    store.goToPage(5);
    TestBed.tick();

    store.correctPage(2);
    TestBed.tick();

    expect(store.page()).toBe(2);
    expect(location.path()).toBe('?page=2');
    expect(pushed).toHaveBeenCalledOnce();
    expect(replaced).toHaveBeenCalledOnce();
  });

  it('stops listening to the URL when it is destroyed', () => {
    const stopListening = vi.fn();
    vi.spyOn(location, 'onUrlChange').mockReturnValue(stopListening);
    create();
    expect(stopListening).not.toHaveBeenCalled();

    TestBed.resetTestingModule();

    expect(stopListening).toHaveBeenCalledOnce();
  });
});
