import { handover } from './handover';
const ticket = { id: 't', tenantId: 'a', issue: 'pump leak' };
const event = (body: string) => ({
  body,
  kind: 'Reply',
  ticketId: 't',
  tenantId: 'a',
  id: body,
  actor: 'm',
  recorded: '',
  position: 1,
});
it('keeps latest contact, ranks relevant replies, deduplicates and caps results', () => {
  const records = ['called', 'called', 'parking', 'pump', 'pump leak'].map(event);
  expect(handover(ticket, records).map((e) => e.excerpt)).toEqual(['called', 'pump leak', 'pump']);
});
it('omits private, unexpected, foreign and unrelated entries', () => {
  const e = event('sensitive');
  expect(
    handover(ticket, [
      { ...e, kind: 'Private' },
      { ...e, kind: 'Unknown' },
      { ...e, tenantId: 'b' },
      { ...e, ticketId: 'other' },
    ]),
  ).toEqual([]);
});
it('quotes an actual field outcome without rephrasing it', () => {
  const row = { ...event('Access unavailable · 0 min'), kind: 'No access' };
  expect(handover(ticket, [row])[0].excerpt).toBe(row.body);
});
