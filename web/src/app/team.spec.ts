import { instant, localTime } from './team';
it('converts a company-local date across UTC midnight', () => {
  expect(instant('2026-01-03T02:00', 'Asia/Kolkata')).toBe('2026-01-02T20:30:00.000Z');
  expect(localTime('2026-01-02T20:30:00Z', 'Asia/Kolkata')).toBe('2026-01-03T02:00:00');
});
