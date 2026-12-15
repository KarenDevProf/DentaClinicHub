import { describe, expect, it } from 'vitest';
import { fromWeek, summarize, toWeek } from './hours';

describe('opening hours', () => {
  const api = [
    { day: 1, start: '09:00:00', end: '13:00:00' },
    { day: 1, start: '14:00:00', end: '19:00:00' },
    { day: 6, start: '10:00:00', end: '15:00:00' },
  ];

  it('round-trips between the API and the weekly editor', () => {
    const week = toWeek(api);
    expect(week[1]).toEqual([
      { start: '09:00', end: '13:00' },
      { start: '14:00', end: '19:00' },
    ]);
    expect(week[7]).toEqual([]);
    expect(fromWeek(week)).toEqual(api);
  });

  it('summarizes open days only', () => {
    expect(summarize(api, (d) => ['', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'][d] ?? '')).toEqual(['Mon 09:00–13:00, 14:00–19:00', 'Sat 10:00–15:00']);
  });
});
