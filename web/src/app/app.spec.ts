import { TestBed } from '@angular/core/testing';
import { NEVER } from 'rxjs';
import { App } from './app';
import { StoriesApi } from './stories/data/stories-api';
import { StoryEvents } from './stories/data/story-events';

describe('App', () => {
  it('hosts the header and the story list', () => {
    TestBed.configureTestingModule({
      providers: [
        { provide: StoriesApi, useValue: { getStories: () => NEVER } },
        { provide: StoryEvents, useValue: { events: NEVER } },
      ],
    });
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;

    expect(el.querySelector('h1')?.textContent).toContain('Hacker News');
    expect(el.querySelector('app-story-list')).not.toBeNull();
  });
});
