import { timeAgo } from './time-ago';

describe('timeAgo', () => {
  const now = Date.parse('2026-12-11T12:00:00Z');

  it.each([
    ['2026-12-11T11:59:40Z', 'just now'],
    ['2026-12-11T11:55:00Z', '5 minutes ago'],
    ['2026-12-11T09:30:00Z', '2 hours ago'],
    ['2026-12-08T12:00:00Z', '3 days ago'],
    ['2026-12-11T12:00:30Z', 'just now'],
  ])('formats %s as "%s"', (iso, expected) => {
    expect(timeAgo(iso, now)).toBe(expected);
  });
});
