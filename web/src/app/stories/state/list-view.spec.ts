import { ListView, queryFromView, viewFromQuery } from './list-view';

describe('viewFromQuery', () => {
  it('reads the search term and page', () => {
    expect(viewFromQuery('q=show+hn&page=3')).toEqual({ feed: 'newest', term: 'show hn', page: 3 });
  });

  it('defaults to no search on page 1', () => {
    expect(viewFromQuery('')).toEqual({ feed: 'newest', term: '', page: 1 });
  });

  it('reads the front page when asked, and the newest list for anything else', () => {
    expect(viewFromQuery('feed=top&q=rust').feed).toBe('top');
    expect(
      ['', 'feed=newest', 'feed=best', 'feed=TOP', 'feed='].map((q) => viewFromQuery(q).feed),
    ).toEqual(Array(5).fill('newest'));
  });

  it('ignores arguments it does not know', () => {
    expect(viewFromQuery('page=2&pageSize=500&utm_source=x&search=rust')).toEqual({
      feed: 'newest',
      term: '',
      page: 2,
    });
  });

  it.each(['0', '-1', 'abc', '2.5', '1e3', ' 2', '02', '', '99999999999'])(
    'falls back to page 1 for page=%s',
    (page) => {
      expect(viewFromQuery(`page=${encodeURIComponent(page)}`).page).toBe(1);
    },
  );

  it('trims the search term and cuts it to the length the API accepts', () => {
    expect(viewFromQuery('q=++rust++').term).toBe('rust');
    expect(viewFromQuery(`q=${'a'.repeat(150)}`).term).toHaveLength(100);
  });

  it('reads a page of several digits, up to nine', () => {
    expect(viewFromQuery('page=12').page).toBe(12);
    expect(viewFromQuery('page=999999999').page).toBe(999_999_999);
    expect(viewFromQuery('page=1000000000').page).toBe(1);
  });

  it('trims before cutting, so leading spaces do not cost characters', () => {
    expect(viewFromQuery(`q=++${'a'.repeat(100)}`).term).toBe('a'.repeat(100));
  });

  it('trims again after cutting, so the cut cannot leave a trailing space', () => {
    expect(viewFromQuery(`q=${'a'.repeat(99)}+bcd`).term).toBe('a'.repeat(99));
  });

  it('uses the first value when an argument is repeated', () => {
    expect(viewFromQuery('page=2&page=9&q=a&q=b')).toEqual({ feed: 'newest', term: 'a', page: 2 });
  });
});

describe('queryFromView', () => {
  it('leaves defaults out', () => {
    expect(queryFromView({ feed: 'newest', term: '', page: 1 })).toBe('');
  });

  it('writes what differs from the defaults', () => {
    expect(queryFromView({ feed: 'newest', term: 'show hn', page: 1 })).toBe('q=show+hn');
    expect(queryFromView({ feed: 'newest', term: '', page: 4 })).toBe('page=4');
    expect(queryFromView({ feed: 'top', term: '', page: 1 })).toBe('feed=top');
    expect(queryFromView({ feed: 'top', term: 'go', page: 2 })).toBe('feed=top&q=go&page=2');
  });

  it('round-trips a term with reserved characters', () => {
    const view: ListView = { feed: 'top', term: 'c# & f#?=', page: 2 };

    expect(viewFromQuery(queryFromView(view))).toEqual(view);
  });
});
