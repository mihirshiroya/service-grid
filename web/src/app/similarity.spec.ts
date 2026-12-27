import { intakeMatches } from './similarity';
const sample = (issue: string, state = 'Closed') => ({ issue, state });
it('ranks the closest example and excludes canceled jobs', () => {
  const results = intakeMatches('AC leak', [
    sample('Leak AC upstairs'),
    sample('AC leak', 'Canceled'),
    sample('ac LEAK!'),
  ]);
  expect(results.map((r) => r.row.issue)).toEqual(['ac LEAK!', 'Leak AC upstairs']);
});
it('abstains on weak matches, punctuation and unseen sites', () => {
  expect(intakeMatches('AC not working', [sample('AC leak')])).toEqual([]);
  expect(intakeMatches('!!!', [sample('!!!')])).toEqual([]);
  expect(intakeMatches('AC leak', [])).toEqual([]);
});
it('supports multilingual words and keeps the newest example first for ties', () => {
  const rows = [sample('पानी रिसाव', 'New'), sample('पानी रिसाव')];
  expect(intakeMatches('पानी रिसाव', rows)[0].row).toBe(rows[0]);
});
