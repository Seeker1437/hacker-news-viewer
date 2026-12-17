import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CommentPage } from './comment';
import { StoriesQuery, StoryPage } from './story';

@Service()
export class StoriesApi {
  private readonly http = inject(HttpClient);

  getStories({ feed, search, page, pageSize, anchor }: StoriesQuery): Observable<StoryPage> {
    const term = search.trim();
    return this.http.get<StoryPage>('/api/stories', {
      params: {
        ...(feed === 'top' ? { feed } : {}),
        ...(term ? { search: term } : {}),
        page,
        pageSize,
        ...(anchor === undefined ? {} : { anchor }),
      },
    });
  }

  /** The first comment threads of a story, each with a few replies nested under it. */
  getComments(storyId: number, threads: number): Observable<CommentPage> {
    return this.http.get<CommentPage>(`/api/stories/${storyId}/comments`, { params: { threads } });
  }
}
