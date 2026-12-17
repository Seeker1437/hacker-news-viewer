import { TestBed } from '@angular/core/testing';
import { StoryEvent, StoryEvents } from './story-events';

class FakeEventSource extends EventTarget {
  static readonly CONNECTING = 0;
  static readonly CLOSED = 2;
  static opened: FakeEventSource[] = [];
  closed = false;
  readyState = FakeEventSource.CONNECTING;

  constructor(readonly url: string) {
    super();
    FakeEventSource.opened.push(this);
  }

  close() {
    this.closed = true;
  }

  /** The server answered with an error, which a browser does not retry. */
  giveUp() {
    this.readyState = FakeEventSource.CLOSED;
    this.send('error');
  }

  send(type: string, data?: string) {
    this.dispatchEvent(Object.assign(new Event(type), { data }));
  }
}

describe('StoryEvents', () => {
  let heard: StoryEvent[];
  let source: FakeEventSource;
  let stop: () => void;

  beforeEach(() => {
    FakeEventSource.opened = [];
    vi.stubGlobal('EventSource', FakeEventSource);
    heard = [];
    const subscription = TestBed.inject(StoryEvents).events.subscribe((event) => heard.push(event));
    stop = () => subscription.unsubscribe();
    source = FakeEventSource.opened[0];
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('opens one connection to the event endpoint when subscribed to', () => {
    expect(FakeEventSource.opened.map((opened) => opened.url)).toEqual(['/api/stories/events']);
  });

  it('opens nothing until something subscribes', () => {
    FakeEventSource.opened = [];
    void TestBed.inject(StoryEvents).events;

    expect(FakeEventSource.opened).toEqual([]);
  });

  it('reports the connection opening and closing', () => {
    source.send('open');
    source.send('error');
    source.send('open');

    expect(heard).toEqual([{ type: 'open' }, { type: 'closed' }, { type: 'open' }]);
  });

  it('reports a new story without caring what the message says', () => {
    source.send('newest', '{"newest":123}');
    source.send('newest', 'not json');

    expect(heard).toEqual([{ type: 'newest' }, { type: 'newest' }]);
  });

  it('reports the new counts of a story', () => {
    source.send('story', '{"id":42,"score":128,"comments":37}');

    expect(heard).toEqual([{ type: 'story', id: 42, score: 128, comments: 37 }]);
  });

  it.each([
    'not json',
    'null',
    '[]',
    '{}',
    '{"id":42,"score":1}',
    '{"id":"42","score":1,"comments":0}',
    '{"id":42,"score":1.5,"comments":0}',
    '{"id":42,"score":1,"comments":null}',
  ])('ignores a story message it cannot use: %s', (data) => {
    source.send('story', data);

    expect(heard).toEqual([]);
  });

  it('reports the summary learned for a story', () => {
    source.send('summary', '{"id":42,"summary":"What the article says."}');

    expect(heard).toEqual([{ type: 'summary', id: 42, summary: 'What the article says.' }]);
  });

  it.each([
    'not json',
    'null',
    '{}',
    '{"id":42}',
    '{"id":"42","summary":"x"}',
    '{"id":42,"summary":""}',
    '{"id":42,"summary":"   "}',
    '{"id":42,"summary":7}',
  ])('ignores a summary message it cannot use: %s', (data) => {
    source.send('summary', data);

    expect(heard).toEqual([]);
  });

  it('says nothing about keep-alive messages', () => {
    source.send('ping', '{}');

    expect(heard).toEqual([]);
  });

  it('leaves a dropped connection to the browser, which retries it by itself', () => {
    vi.useFakeTimers();

    source.send('error');
    vi.advanceTimersByTime(120_000);

    expect(FakeEventSource.opened).toHaveLength(1);
  });

  it('opens a new connection when the browser has given up, waiting longer each time', () => {
    vi.useFakeTimers();

    source.giveUp();
    vi.advanceTimersByTime(1_999);
    expect(FakeEventSource.opened).toHaveLength(1);
    vi.advanceTimersByTime(1);
    expect(FakeEventSource.opened).toHaveLength(2);

    FakeEventSource.opened[1].giveUp();
    vi.advanceTimersByTime(3_999);
    expect(FakeEventSource.opened).toHaveLength(2);
    vi.advanceTimersByTime(1);
    expect(FakeEventSource.opened).toHaveLength(3);

    FakeEventSource.opened[2].send('open');
    expect(heard).toEqual([{ type: 'closed' }, { type: 'closed' }, { type: 'open' }]);
    FakeEventSource.opened[2].giveUp();
    vi.advanceTimersByTime(2_000);
    expect(FakeEventSource.opened).toHaveLength(4);
  });

  it('stops trying when unsubscribed from while waiting to try again', () => {
    vi.useFakeTimers();
    source.giveUp();

    stop();
    vi.advanceTimersByTime(120_000);

    expect(FakeEventSource.opened).toHaveLength(1);
  });

  it('closes the connection when unsubscribed from', () => {
    expect(source.closed).toBe(false);

    stop();

    expect(source.closed).toBe(true);
  });
});
