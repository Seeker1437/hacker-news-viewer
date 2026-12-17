import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { StoriesApi } from './stories-api';
import { StoryPage } from './story';

describe('StoriesApi', () => {
  let api: StoriesApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(StoriesApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('requests a page and returns the response body', () => {
    const body: StoryPage = {
      items: [
        {
          id: 1,
          title: 'A story',
          url: null,
          by: 'pg',
          time: '2026-12-11T10:00:00+00:00',
          score: 5,
          comments: 2,
          summary: null,
        },
      ],
      page: 2,
      pageSize: 20,
      totalCount: 21,
      totalPages: 2,
      anchor: 1,
      newerCount: 0,
    };
    let received: StoryPage | undefined;

    api.getStories({ search: '', page: 2, pageSize: 20 }).subscribe((page) => (received = page));

    const request = http.expectOne((req) => req.url === '/api/stories');
    expect(request.request.method).toBe('GET');
    expect(request.request.params.get('page')).toBe('2');
    expect(request.request.params.get('pageSize')).toBe('20');
    request.flush(body);
    expect(received).toEqual(body);
  });

  it.each(['', '   '])('omits the search param when the term is blank (%j)', (search) => {
    api.getStories({ search, page: 1, pageSize: 20 }).subscribe();

    const request = http.expectOne((req) => req.url === '/api/stories');
    expect(request.request.params.has('search')).toBe(false);
    request.flush(null);
  });

  it('sends the trimmed search term', () => {
    api.getStories({ search: ' rust ', page: 1, pageSize: 20 }).subscribe();

    const request = http.expectOne((req) => req.url === '/api/stories');
    expect(request.request.params.get('search')).toBe('rust');
    request.flush(null);
  });

  it('names the front page, and names no list for the newest stories', () => {
    api.getStories({ feed: 'top', search: '', page: 1, pageSize: 20 }).subscribe();
    api.getStories({ feed: 'newest', search: '', page: 1, pageSize: 20 }).subscribe();
    api.getStories({ search: '', page: 1, pageSize: 20 }).subscribe();

    const requests = http.match((req) => req.url === '/api/stories');
    expect(requests.map((request) => request.request.params.get('feed'))).toEqual([
      'top',
      null,
      null,
    ]);
    requests.forEach((request) => request.flush(null));
  });

  it('sends the anchor only when one is given', () => {
    api.getStories({ search: '', page: 2, pageSize: 20, anchor: 4242 }).subscribe();
    api.getStories({ search: '', page: 1, pageSize: 20 }).subscribe();

    const [anchored, fresh] = http.match((req) => req.url === '/api/stories');
    expect(anchored.request.params.get('anchor')).toBe('4242');
    expect(fresh.request.params.has('anchor')).toBe(false);
    anchored.flush(null);
    fresh.flush(null);
  });
});
