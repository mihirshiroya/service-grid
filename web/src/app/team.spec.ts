import { instant, localTime } from './team';
it('converts a company-local date across UTC midnight', () => {
  expect(instant('2026-01-03T02:00', 'Asia/Kolkata')).toBe('2026-01-02T20:30:00.000Z');
  expect(localTime('2026-01-02T20:30:00Z', 'Asia/Kolkata')).toBe('2026-01-03T02:00:00');
});
import { closeoutChecks, withParts } from './team';
const draft = {
  summary: 'Checked seal',
  minutes: 10,
  signed: true,
  parts: '',
  reason: '',
  review: '',
  finishedAt: '',
};
it('distinguishes completion, follow-up and no access', () => {
  const zone = 'Asia/Kolkata';
  expect(closeoutChecks(draft, 'Completed', zone)).toEqual([]);
  expect(closeoutChecks(draft, 'Follow-up needed', zone)).toHaveLength(2);
  const blocked = { ...draft, summary: '', reason: 'Locked', review: '2030-01-02T09:30' };
  expect(closeoutChecks(blocked, 'No access', zone, Date.parse('2030-01-02T03:59Z'))).toEqual([]);
  expect(closeoutChecks(blocked, 'No access', zone, Date.parse('2030-01-02T04:00Z'))).toHaveLength(
    1,
  );
  expect(closeoutChecks({ ...draft, minutes: 1.5, signed: false }, 'Completed', zone)).toHaveLength(
    2,
  );
});
it('never replaces a missing summary with parts or repeats a line', () => {
  expect(withParts('', 'Valve')).toBeNull();
  expect(withParts('Done', 'Valve')).toBe('Done\nParts · Valve');
  expect(withParts('Done\nParts · Valve', 'Valve')).toBeNull();
  expect(withParts('a'.repeat(4000), 'Valve')).toBeNull();
});
