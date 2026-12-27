import { localDay, moveMonth, Dialogs } from './controls';

it('keeps local dates stable across February and year changes', () => {
  expect(localDay(moveMonth(new Date(2024, 0, 31), 1))).toBe('2024-02-29');
  expect(localDay(moveMonth(new Date(2025, 2, 31), -1))).toBe('2025-02-28');
  expect(localDay(moveMonth(new Date(2025, 0, 1), -1))).toBe('2024-12-01');
});
it('does not replace an outstanding confirmation', async () => {
  const dialogs = new Dialogs();
  const first = dialogs.open('First');
  expect(await dialogs.open('Second')).toBeNull();
  dialogs.current()!.finish(null);
  expect(await first).toBeNull();
  expect(dialogs.current()).toBeNull();
});
